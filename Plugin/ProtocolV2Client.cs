using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace AquaTogether.Plugin
{
    [Flags]
    public enum RemotePlayerFlags : byte
    {
        None = 0,
        Swimming = 1,
        Dead = 2,
        InVehicle = 4,
        InBase = 8,
        UsingTool = 16,
    }

    [Flags]
    public enum ProtocolCapabilities : uint
    {
        None = 0,
        Velocity = 1 << 0,
        GamePlugin = 1 << 1,
        SavedStateOnResume = 1 << 2,
        PlayerListSync = 1 << 3,
    }

    public struct NetPlayerState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Quaternion Rotation;
        public float Health;
        public float Oxygen;
        public float Food;
        public float Water;
        public RemotePlayerFlags Flags;

        public static NetPlayerState Default => new NetPlayerState
        {
            Rotation = Quaternion.identity,
            Health = 100f,
            Oxygen = 45f,
            Food = 100f,
            Water = 100f,
        };
    }

    public sealed class RemotePlayerSnapshot
    {
        public ushort Id;
        public string Name;
        public NetPlayerState State;
        public long ReceivedTicksUtc;
    }

    /// <summary>
    /// Unity/net472-compatible TCP client speaking the exact AquaTogether Protocol v2 binary wire format.
    /// Zero external NuGet dependencies. All callbacks for Unity objects are queued onto MainThreadQueue.
    /// </summary>
    public sealed class ProtocolV2Client : IDisposable
    {
        public const int ProtocolVersion = 2;
        public const string PluginVersion = "0.2.0";
        private const int MaxPacketSize = 16 * 1024;
        private const int NonceSize = 16;
        private const int TokenSize = 16;
        private const int ProofSize = 32;
        private const int MaxVersionLength = 32;
        private static readonly byte[] AuthSalt = Encoding.UTF8.GetBytes("AquaTogether.Auth.v1");
        private static readonly ProtocolCapabilities DefaultCapabilities = ProtocolCapabilities.Velocity | ProtocolCapabilities.GamePlugin | ProtocolCapabilities.SavedStateOnResume | ProtocolCapabilities.PlayerListSync;

        private enum PacketType : byte
        {
            ServerChallenge = 1,
            ClientHello = 2,
            ServerWelcome = 3,
            ServerReject = 4,
            PlayerState = 5,
            WorldSnapshot = 6,
            PlayerJoined = 7,
            PlayerLeft = 8,
            Chat = 9,
            Ping = 10,
            Pong = 11,
            Disconnect = 12,
            StateCorrection = 13,
            PlayerListRequest = 14,
            PlayerListResponse = 15,
        }

        private readonly string _tokenFilePath;
        private readonly object _sendLock = new object();
        private readonly ConcurrentQueue<Action> _mainQueue = new ConcurrentQueue<Action>();
        private readonly ConcurrentDictionary<ushort, RemotePlayerSnapshot> _players = new ConcurrentDictionary<ushort, RemotePlayerSnapshot>();

        private TcpClient _tcp;
        private NetworkStream _stream;
        private Thread _recvThread;
        private Thread _pingThread;
        private volatile bool _running;
        private volatile bool _connected;
        private string _host = "";
        private int _port;
        private string _name = "";
        private string _password = "";
        private int _seq;

        public bool IsConnected => _connected;
        public bool IsRunning => _running;
        public ushort LocalId { get; private set; }
        public string ServerName { get; private set; } = "";
        public string ServerVersion { get; private set; } = "";
        public ProtocolCapabilities ServerCapabilities { get; private set; }
        public float WorldTime { get; private set; }
        public int RoundTripMs { get; private set; }
        public string StatusText { get; private set; } = "Disconnected";
        public string LastError { get; private set; } = "";

        public event Action<RemotePlayerSnapshot> PlayerJoined;
        public event Action<ushort> PlayerLeft;
        public event Action<RemotePlayerSnapshot> PlayerUpdated;
        public event Action<RemotePlayerSnapshot[]> PlayerListReceived;
        public event Action<string, string> ChatReceived;
        public event Action<string> StatusChanged;
        public event Action<string> ErrorOccurred;
        public event Action<NetPlayerState> StateCorrected;

        public ProtocolV2Client(string tokenFilePath)
        {
            _tokenFilePath = tokenFilePath;
        }

        public void PumpMainThread()
        {
            int processed = 0;
            while (processed < 128 && _mainQueue.TryDequeue(out var action))
            {
                processed++;
                try { action(); } catch { }
            }
        }

        public RemotePlayerSnapshot[] GetRemotePlayers()
        {
            var list = new List<RemotePlayerSnapshot>(_players.Count);
            foreach (var kv in _players) list.Add(kv.Value);
            return list.ToArray();
        }

        public void Connect(string host, int port, string name, string password)
        {
            if (_running) return;
            _host = (host ?? "").Trim();
            _port = port;
            _name = (name ?? "").Trim();
            _password = password ?? "";
            LastError = "";
            _players.Clear();

            if (_host.Length == 0 || _port < 1 || _port > 65535 || _name.Length < 2 || _name.Length > 24)
            {
                RaiseError("Invalid host, port (1-65535), or player name (2-24 chars).");
                return;
            }

            _running = true;
            SetStatus("Connecting");
            _recvThread = new Thread(NetworkLoop) { IsBackground = true, Name = "AquaTogether-Recv" };
            _recvThread.Start();
        }

        public void Disconnect()
        {
            bool wasRunning = _running;
            _running = false;
            _connected = false;
            if (wasRunning && _stream != null)
            {
                try { SendPacket(BuildDisconnect("Plugin quit")); } catch { }
            }
            try { _tcp?.Close(); } catch { }
            _players.Clear();
            SetStatus("Disconnected");
        }

        public void SendState(NetPlayerState state)
        {
            if (!_connected) return;
            if (!IsFinite(state.Position) || !IsFinite(state.Velocity) || !IsFinite(state.Rotation)) return;
            uint seq = (uint)Interlocked.Increment(ref _seq);
            SendPacket(BuildPlayerState(seq, state));
        }

        public void SendChat(string text)
        {
            if (!_connected || string.IsNullOrEmpty(text)) return;
            var trimmed = text.Trim();
            if (trimmed.Length == 0) return;
            if (trimmed.Length > 200) trimmed = trimmed.Substring(0, 200);
            SendPacket(BuildChat(trimmed));
        }

        public void RequestPlayerList()
        {
            if (!_connected) return;
            SendPacket(BuildPlayerListRequest());
        }

        private static byte[] BuildPlayerListRequest()
        {
            using var ms = new MemoryStream();
            using var w = new BinaryWriter(ms, Encoding.UTF8);
            w.Write((byte)PacketType.PlayerListRequest);
            return ms.ToArray();
        }

        private void NetworkLoop()
        {
            try
            {
                _tcp = new TcpClient { NoDelay = true };
                var ar = _tcp.BeginConnect(_host, _port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(8)))
                {
                    throw new TimeoutException("Connection timed out.");
                }
                _tcp.EndConnect(ar);
                _stream = _tcp.GetStream();
                SetStatus("Authenticating");

                var header = new byte[4];
                while (_running)
                {
                    if (!ReadExact(_stream, header, 4)) break;
                    uint len = ReadUInt32LE(header, 0);
                    if (len == 0 || len > MaxPacketSize) throw new InvalidDataException("Invalid frame length: " + len);
                    var payload = new byte[len];
                    if (!ReadExact(_stream, payload, (int)len)) break;
                    HandlePacket(payload);
                }
            }
            catch (Exception ex)
            {
                if (_running) RaiseError(ex.Message);
            }
            finally
            {
                _connected = false;
                _running = false;
                try { _tcp?.Close(); } catch { }
                var existingIds = new List<ushort>(_players.Keys);
                _players.Clear();
                foreach (var id in existingIds)
                    _mainQueue.Enqueue(() => PlayerLeft?.Invoke(id));
                SetStatus("Disconnected");
            }
        }

        private void PingLoop()
        {
            while (_running && _connected)
            {
                Thread.Sleep(3000);
                if (!_running || !_connected) break;
                SendPacket(BuildPing(Stopwatch.GetTimestamp()));
            }
        }

        private void HandlePacket(byte[] payload)
        {
            using (var ms = new MemoryStream(payload))
            using (var r = new BinaryReader(ms, Encoding.UTF8))
            {
                var type = (PacketType)r.ReadByte();
                switch (type)
                {
                    case PacketType.ServerChallenge:
                        {
                            int proto = r.ReadInt32();
                            byte[] nonce = ReadBlock(r, NonceSize);
                            bool pwReq = r.ReadByte() == 1;
                            string srvName = ReadStr(r, 128);
                            ServerName = srvName;
                            ServerCapabilities = (ProtocolCapabilities)r.ReadUInt32();
                            ServerVersion = ReadStr(r, MaxVersionLength * 2);
                            if (proto != ProtocolVersion)
                            {
                                RaiseError($"Protocol mismatch: server v{proto}, plugin v{ProtocolVersion}");
                                _running = false;
                                return;
                            }
                            byte[] proof = pwReq ? ComputeProof(_password, nonce) : new byte[ProofSize];
                            byte[] token = LoadToken(_host, _port, _name) ?? new byte[0];
                            SendPacket(BuildClientHello(ProtocolVersion, _name, proof, token));
                            break;
                        }
                    case PacketType.ServerReject:
                        {
                            byte reason = r.ReadByte();
                            string msg = ReadStr(r, 512);
                            RaiseError($"Rejected ({reason}): {msg}");
                            _running = false;
                            break;
                        }
                    case PacketType.ServerWelcome:
                        {
                            LocalId = r.ReadUInt16();
                            byte[] token = ReadBlock(r, TokenSize);
                            ServerName = ReadStr(r, 128);
                            WorldTime = r.ReadSingle();
                            r.ReadByte(); // maxPlayers
                            r.ReadByte(); // resumed
                            bool hasSaved = r.ReadByte() == 1;
                            if (hasSaved) ReadState(r);
                            int count = r.ReadByte();
                            SaveToken(_host, _port, _name, token);
                            _players.Clear();
                            for (int i = 0; i < count; i++)
                            {
                                ushort id = r.ReadUInt16();
                                string pname = ReadStr(r, 96);
                                var st = ReadState(r);
                                var snap = new RemotePlayerSnapshot { Id = id, Name = pname, State = st, ReceivedTicksUtc = DateTime.UtcNow.Ticks };
                                _players[id] = snap;
                                _mainQueue.Enqueue(() => PlayerJoined?.Invoke(snap));
                            }
                            _connected = true;
                            SetStatus("Connected");
                            _pingThread = new Thread(PingLoop) { IsBackground = true, Name = "AquaTogether-Ping" };
                            _pingThread.Start();
                            break;
                        }
                    case PacketType.PlayerJoined:
                        {
                            ushort id = r.ReadUInt16();
                            string pname = ReadStr(r, 96);
                            var st = ReadState(r);
                            long nowTicks = DateTime.UtcNow.Ticks;
                            var snap = new RemotePlayerSnapshot { Id = id, Name = pname, State = st, ReceivedTicksUtc = nowTicks };
                            _players[id] = snap;
                            var snapCopy = new RemotePlayerSnapshot { Id = id, Name = pname, State = st, ReceivedTicksUtc = nowTicks };
                            _mainQueue.Enqueue(() => PlayerJoined?.Invoke(snapCopy));
                            break;
                        }
                    case PacketType.PlayerLeft:
                        {
                            ushort id = r.ReadUInt16();
                            _players.TryRemove(id, out _);
                            _mainQueue.Enqueue(() => PlayerLeft?.Invoke(id));
                            break;
                        }
                    case PacketType.WorldSnapshot:
                        {
                            r.ReadUInt32(); // tick
                            WorldTime = r.ReadSingle();
                            int count = r.ReadByte();
                            long nowTicks = DateTime.UtcNow.Ticks;
                            for (int i = 0; i < count; i++)
                            {
                                ushort id = r.ReadUInt16();
                                var st = ReadState(r);
                                if (_players.TryGetValue(id, out var existing))
                                {
                                    existing.State = st;
                                    existing.ReceivedTicksUtc = nowTicks;
                                    var snapshotCopy = new RemotePlayerSnapshot { Id = existing.Id, Name = existing.Name, State = st, ReceivedTicksUtc = nowTicks };
                                    _mainQueue.Enqueue(() => PlayerUpdated?.Invoke(snapshotCopy));
                                }
                            }
                            break;
                        }
                    case PacketType.StateCorrection:
                        {
                            r.ReadUInt32(); // ackSeq
                            var st = ReadState(r);
                            _mainQueue.Enqueue(() => StateCorrected?.Invoke(st));
                            break;
                        }
                    case PacketType.Chat:
                        {
                            ushort sid = r.ReadUInt16();
                            string text = ReadStr(r, 800);
                            string who = sid == LocalId ? _name : (_players.TryGetValue(sid, out var sp) ? sp.Name : "?");
                            _mainQueue.Enqueue(() => ChatReceived?.Invoke(who, text));
                            break;
                        }
                    case PacketType.Pong:
                        {
                            long stamp = r.ReadInt64();
                            long ms = Math.Max(0, (Stopwatch.GetTimestamp() - stamp) * 1000 / Stopwatch.Frequency);
                            RoundTripMs = (int)ms;
                            break;
                        }
                    case PacketType.PlayerListResponse:
                        {
                            int count = r.ReadByte();
                            long nowTicks = DateTime.UtcNow.Ticks;
                            var list = new List<RemotePlayerSnapshot>(count);
                            for (int i = 0; i < count; i++)
                            {
                                ushort id = r.ReadUInt16();
                                string pname = ReadStr(r, 96);
                                var st = ReadState(r);
                                list.Add(new RemotePlayerSnapshot { Id = id, Name = pname, State = st, ReceivedTicksUtc = nowTicks });
                            }
                            foreach (var snap in list) _players[snap.Id] = snap;
                            _mainQueue.Enqueue(() => PlayerListReceived?.Invoke(list.ToArray()));
                            break;
                        }
                    case PacketType.Disconnect:
                        {
                            string reason = ReadStr(r, 512);
                            RaiseError("Disconnected by server: " + reason);
                            _running = false;
                            break;
                        }
                }
            }
        }

        private void SendPacket(byte[] payload)
        {
            if (_stream == null || payload.Length == 0 || payload.Length > MaxPacketSize) return;
            lock (_sendLock)
            {
                try
                {
                    var lenBytes = BitConverter.GetBytes((uint)payload.Length);
                    if (!BitConverter.IsLittleEndian) Array.Reverse(lenBytes);
                    _stream.Write(lenBytes, 0, 4);
                    _stream.Write(payload, 0, payload.Length);
                }
                catch (Exception ex)
                {
                    if (_running) RaiseError("Send error: " + ex.Message);
                    _running = false;
                }
            }
        }

        private void SetStatus(string status)
        {
            StatusText = status;
            _mainQueue.Enqueue(() => StatusChanged?.Invoke(status));
        }

        private void RaiseError(string msg)
        {
            LastError = msg;
            _mainQueue.Enqueue(() => ErrorOccurred?.Invoke(msg));
        }

        private static byte[] ComputeProof(string password, byte[] nonce)
        {
            var pwBytes = Encoding.UTF8.GetBytes(password ?? string.Empty);
            using (var pbkdf2 = new Rfc2898DeriveBytes(pwBytes, AuthSalt, 20000, HashAlgorithmName.SHA256))
            {
                byte[] derivedKey = pbkdf2.GetBytes(32);
                using (var hmac = new HMACSHA256(derivedKey))
                {
                    return hmac.ComputeHash(nonce);
                }
            }
        }

        private static byte[] BuildClientHello(int proto, string name, byte[] proof, byte[] token)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)PacketType.ClientHello);
                w.Write(proto);
                WriteStr(w, name);
                WriteBlock(w, proof);
                WriteBlock(w, token);
                w.Write(DefaultCapabilities);
                WriteStr(w, PluginVersion);
                return ms.ToArray();
            }
        }

        private static byte[] BuildPlayerState(uint seq, NetPlayerState s)
        {
            using (var ms = new MemoryStream(80))
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)PacketType.PlayerState);
                w.Write(seq);
                w.Write(s.Position.x); w.Write(s.Position.y); w.Write(s.Position.z);
                w.Write(s.Velocity.x); w.Write(s.Velocity.y); w.Write(s.Velocity.z);
                w.Write(s.Rotation.x); w.Write(s.Rotation.y); w.Write(s.Rotation.z); w.Write(s.Rotation.w);
                w.Write(s.Health); w.Write(s.Oxygen); w.Write(s.Food); w.Write(s.Water);
                w.Write((byte)s.Flags);
                return ms.ToArray();
            }
        }

        private static byte[] BuildChat(string text)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)PacketType.Chat);
                w.Write((ushort)0);
                WriteStr(w, text);
                return ms.ToArray();
            }
        }

        private static byte[] BuildPing(long stamp)
        {
            using (var ms = new MemoryStream(16))
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)PacketType.Ping);
                w.Write(stamp);
                return ms.ToArray();
            }
        }

        private static byte[] BuildDisconnect(string reason)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write((byte)PacketType.Disconnect);
                WriteStr(w, reason);
                return ms.ToArray();
            }
        }

        private static NetPlayerState ReadState(BinaryReader r)
        {
            return new NetPlayerState
            {
                Position = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                Velocity = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                Rotation = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                Health = r.ReadSingle(),
                Oxygen = r.ReadSingle(),
                Food = r.ReadSingle(),
                Water = r.ReadSingle(),
                Flags = (RemotePlayerFlags)r.ReadByte(),
            };
        }

        private static void WriteBlock(BinaryWriter w, byte[] data)
        {
            w.Write((ushort)data.Length);
            if (data.Length > 0) w.Write(data);
        }

        private static byte[] ReadBlock(BinaryReader r, int maxLen)
        {
            int len = r.ReadUInt16();
            if (len > maxLen) throw new InvalidDataException("Block exceeds max length");
            return len == 0 ? new byte[0] : r.ReadBytes(len);
        }

        private static void WriteStr(BinaryWriter w, string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? string.Empty);
            WriteBlock(w, b);
        }

        private static string ReadStr(BinaryReader r, int maxBytes) => Encoding.UTF8.GetString(ReadBlock(r, maxBytes));

        private static bool ReadExact(NetworkStream s, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = s.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        private static uint ReadUInt32LE(byte[] buf, int off)
            => (uint)(buf[off] | (buf[off + 1] << 8) | (buf[off + 2] << 16) | (buf[off + 3] << 24));

        private static bool IsFinite(Vector3 v) => IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z);
        private static bool IsFinite(Quaternion q) => IsFinite(q.x) && IsFinite(q.y) && IsFinite(q.z) && IsFinite(q.w);
        private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        private string TokenKey(string host, int port, string name) => $"{host.ToLowerInvariant()}:{port}:{name.ToLowerInvariant()}";

        private byte[] LoadToken(string host, int port, string name)
        {
            try
            {
                if (!File.Exists(_tokenFilePath)) return null;
                var key = TokenKey(host, port, name) + "=";
                foreach (var line in File.ReadAllLines(_tokenFilePath))
                    if (line.StartsWith(key, StringComparison.Ordinal))
                        return Convert.FromBase64String(line.Substring(key.Length));
            }
            catch { }
            return null;
        }

        private void SaveToken(string host, int port, string name, byte[] token)
        {
            try
            {
                var dir = Path.GetDirectoryName(_tokenFilePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var key = TokenKey(host, port, name);
                var lines = new List<string>();
                if (File.Exists(_tokenFilePath))
                {
                    foreach (var l in File.ReadAllLines(_tokenFilePath))
                        if (!l.StartsWith(key + "=", StringComparison.Ordinal)) lines.Add(l);
                }
                lines.Add(key + "=" + Convert.ToBase64String(token));
                File.WriteAllLines(_tokenFilePath, lines.ToArray());
            }
            catch { }
        }

        public void Dispose() => Disconnect();
    }
}
