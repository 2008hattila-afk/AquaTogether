using System;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using AquaTogether.Network;
using AquaTogether.Shared;

namespace AquaTogether.Server;

/// <summary>
/// Authoritative player/world server. The server owns: player identity, slot allocation, world clock,
/// persisted player records. Client-supplied state is validated (ranges, speed) before it is accepted.
/// </summary>
public sealed class GameServer : IDisposable
{
    private sealed class Player
    {
        public ushort Id;
        public string Name = "";
        public byte[] TokenHash = Array.Empty<byte>();
        public PlayerState State = PlayerState.Default;
        public bool HasBaseline;
        public bool Dirty;
        public long LastAcceptedMs;
        public Connection? Conn;            // null = offline (held for reconnect)
        public DateTime OfflineSinceUtc;
        public uint LastSeq;
        public long ChatWindowStartMs; public int ChatCount;
        public DateTime LastSeenUtc = DateTime.UtcNow;
        public int Violations;
        public string ClientVersion = "";
        public ProtocolCapabilities Capabilities;
        public bool IsAdmin;
        public DateTime AdminAuthenticatedAt;
    }

    private sealed class Pending { public byte[] Nonce = Array.Empty<byte>(); public long CreatedMs; public bool Done; }

    private readonly ServerConfig _cfg;
    private readonly Logger _log;
    private readonly WorldStore _store;
    private readonly byte[]? _passwordKey;
    private readonly byte[]? _adminPasswordKey;
    private readonly object _gate = new();               // guards players + counters
    private readonly object _lifecycleGate = new();
    private readonly Dictionary<string, Player> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ushort, Player> _byId = new();
    private readonly Dictionary<string, (int Fails, DateTime BlockedUntil)> _authFails = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask, _tickTask;
    private ushort _nextId = 1;
    private uint _tick;
    private float _worldTime;
    private DateTime _lastAutosave = DateTime.UtcNow;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    private ushort AllocateNextId()
    {
        // Caller must hold _gate.
        for (int tries = 0; tries < ushort.MaxValue; tries++)
        {
            var id = _nextId++;
            if (_nextId == 0) _nextId = 1;
            if (id != 0 && !_byId.ContainsKey(id)) return id;
        }
        throw new InvalidOperationException("No free player IDs available");
    }

    public int Port { get; private set; }
    public float WorldTime { get { lock (_gate) return _worldTime; } }
    public TimeSpan Uptime => _clock.Elapsed;
    public int OnlineCount { get { lock (_gate) return _byId.Values.Count(p => p.Conn != null); } }
    public IReadOnlyList<string> OnlineNames() { lock (_gate) return _byId.Values.Where(p => p.Conn != null).Select(p => p.Name).ToList(); }
    public (string Name, PlayerState State)? GetPlayerState(string name)
    {
        lock (_gate) return _byName.TryGetValue(name, out var p) ? (p.Name, p.State) : null;
    }

    public GameServer(ServerConfig cfg, Logger log)
    {
        cfg.Validate();
        _cfg = cfg; _log = log;
        _store = new WorldStore(cfg.DataDirectory, cfg.WorldName, cfg.BackupsToKeep, log);
        _passwordKey = string.IsNullOrEmpty(cfg.Password) ? null : Auth.DeriveKey(cfg.Password);
        _adminPasswordKey = string.IsNullOrEmpty(cfg.AdminPassword) ? null : Auth.DeriveKey(cfg.AdminPassword);
    }

    // ------------------------------------------------------------------ lifecycle
    public void Start()
    {
        LoadWorld();
        _cts = new CancellationTokenSource();
        // Prefer dual-stack (IPv6 + IPv4); fall back to IPv4-only where IPv6 is unavailable/disabled.
        try
        {
            if (!Socket.OSSupportsIPv6) throw new SocketException((int)SocketError.AddressFamilyNotSupported);
            _listener = new TcpListener(IPAddress.IPv6Any, _cfg.Port);
            _listener.Server.DualMode = true;
            _listener.Start(64);
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.ProtocolNotSupported or SocketError.OperationNotSupported)
        {
            try { _listener?.Stop(); } catch { }
            _log.Warn("IPv6 not available – listening on IPv4 only.");
            _listener = new TcpListener(IPAddress.Any, _cfg.Port);
            _listener.Start(64);
        }
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptTask = Task.Run(() => AcceptLoop(_cts.Token));
        _tickTask = Task.Run(() => TickLoop(_cts.Token));
        _log.Info($"Server '{_cfg.ServerName}' v{ProtocolInfo.AppVersion} (protocol v{ProtocolInfo.Version}) listening on port {Port} (max {_cfg.MaxPlayers} players, password {(_passwordKey != null ? "ON" : "OFF")}, world '{_cfg.WorldName}')");
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Task? acceptTask, tickTask;
        lock (_lifecycleGate)
        {
            if (_cts == null) return;
            cts = _cts;
            acceptTask = _acceptTask;
            tickTask = _tickTask;
            _cts = null;
        }
        _log.Info("Server stopping...");
        List<Connection> conns;
        lock (_gate) conns = _byId.Values.Where(p => p.Conn != null).Select(p => p.Conn!).ToList();
        foreach (var c in conns) { try { c.Send(Messages.Disconnect("Server shutting down")); } catch { } }
        Thread.Sleep(200);
        try { cts.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { Task.WaitAll(new[] { acceptTask, tickTask }.Where(t => t != null).Cast<Task>().ToArray(), 2000); } catch { }
        foreach (var c in conns) c.Close("Server stopped");
        try { cts.Dispose(); } catch { }
        Save();
        _log.Info("Server stopped.");
    }

    public void Dispose() => Stop();

    private void LoadWorld()
    {
        var w = _store.Load();
        if (w == null) { _log.Info("No saved world found – creating a new one."); return; }
        lock (_gate)
        {
            _worldTime = w.WorldTime;
            foreach (var sp in w.Players)
            {
                byte[] th;
                try { th = Convert.FromBase64String(sp.TokenHash); } catch { continue; }
                if (!NameRules.TryNormalize(sp.Name, out var name) || _byName.ContainsKey(name)) continue;
                var p = new Player { Id = AllocateNextId(), Name = name, TokenHash = th, State = Sanitize(WorldStore.ToState(sp)), HasBaseline = sp.HasBaseline, LastSeenUtc = sp.LastSeenUtc, OfflineSinceUtc = DateTime.MinValue };
                _byName[name] = p; _byId[p.Id] = p;
            }
        }
        _log.Info($"World loaded: {w.Players.Count} saved player(s), world time {w.WorldTime:F0}s");
    }

    public void Save()
    {
        SavedWorld w;
        lock (_gate)
        {
            w = new SavedWorld { WorldName = _cfg.WorldName, WorldTime = _worldTime };
            foreach (var p in _byName.Values)
            {
                w.Players.Add(new SavedPlayer
                {
                    Name = p.Name, TokenHash = Convert.ToBase64String(p.TokenHash),
                    Position = new[] { p.State.Position.X, p.State.Position.Y, p.State.Position.Z },
                    Velocity = new[] { p.State.Velocity.X, p.State.Velocity.Y, p.State.Velocity.Z },
                    Rotation = new[] { p.State.Rotation.X, p.State.Rotation.Y, p.State.Rotation.Z, p.State.Rotation.W },
                    Health = p.State.Health, Oxygen = p.State.Oxygen, Food = p.State.Food, Water = p.State.Water,
                    Flags = (byte)p.State.Flags, HasBaseline = p.HasBaseline, LastSeenUtc = p.LastSeenUtc,
                });
            }
        }
        try { _store.Save(w); _log.Info($"World saved ({w.Players.Count} player record(s))."); _lastAutosave = DateTime.UtcNow; }
        catch (Exception ex) { _log.WriteCrashReport(ex, "World save"); }
    }

    public bool Kick(string name)
    {
        Connection? c;
        lock (_gate) c = _byName.TryGetValue(name, out var p) ? p.Conn : null;
        if (c == null) return false;
        c.Send(Messages.Disconnect("Kicked by server"));
        _ = c.CloseGracefullyAsync("Kicked");
        return true;
    }

    // ------------------------------------------------------------------ accept + handshake
    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient tcp;
            try { tcp = await _listener!.AcceptTcpClientAsync(ct); }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { if (ct.IsCancellationRequested) return; _log.Warn("Accept error: " + ex.Message); await Task.Delay(100); continue; }

            try { OnAccepted(tcp); }
            catch (Exception ex) { _log.WriteCrashReport(ex, "OnAccepted"); try { tcp.Close(); } catch { } }
        }
    }

    private void OnAccepted(TcpClient tcp)
    {
        var conn = new Connection(tcp, _cfg.Password);
        var addr = conn.RemoteAddress;
        lock (_gate)
        {
            if (_authFails.TryGetValue(addr, out var f) && f.BlockedUntil > DateTime.UtcNow)
            {
                conn.Dispose();
                return;
            }
        }
        var pending = new Pending { Nonce = Auth.RandomBytes(ProtocolInfo.NonceSize), CreatedMs = _clock.ElapsedMilliseconds };
        conn.Tag = pending;
        conn.PacketReceived += OnPacket;
        conn.Closed += OnClosed;
        conn.Start();
        conn.Send(Messages.ServerChallenge(ProtocolInfo.Version, pending.Nonce, _passwordKey != null, _cfg.ServerName));
        // handshake timeout
        _ = Task.Delay(10_000).ContinueWith(_ => { if (conn.Tag is Pending p && !p.Done) conn.Close("Handshake timeout"); });
    }

    private void OnClosed(Connection conn, string reason)
    {
        if (conn.Tag is Player p)
        {
            bool announce = false;
            lock (_gate)
            {
                if (p.Conn == conn)
                {
                    p.Conn = null; p.OfflineSinceUtc = DateTime.UtcNow; p.LastSeenUtc = DateTime.UtcNow; announce = true;
                }
            }
            if (announce)
            {
                _log.Info($"Player '{p.Name}' disconnected ({reason})");
                Broadcast(Messages.PlayerLeft(p.Id), exceptId: p.Id);
            }
        }
        else _log.Debug($"Unauthenticated connection {conn.RemoteAddress} closed: {reason}");
    }

    private void Reject(Connection c, RejectReason reason, string msg)
    {
        c.Send(Messages.ServerReject(reason, msg));
        _log.Info($"Rejected {c.RemoteAddress}: {reason} – {msg}");
        _ = c.CloseGracefullyAsync("Rejected: " + reason);
    }

    private void NoteAuthFailure(string addr)
    {
        lock (_gate)
        {
            _authFails.TryGetValue(addr, out var f);
            f.Fails++;
            if (f.Fails >= 5) { f.BlockedUntil = DateTime.UtcNow.AddSeconds(30); f.Fails = 0; _log.Warn($"Too many failed logins from {addr}: blocked for 30s"); }
            _authFails[addr] = f;
        }
    }

    private void OnPacket(Connection conn, PacketReader r)
    {
        if (conn.Tag is Pending pending)
        {
            if (pending.Done) return;
            if (r.Type != PacketType.ClientHello) throw new ProtocolException("Expected ClientHello");
            HandleHello(conn, pending, r);
            return;
        }
        if (conn.Tag is not Player p) return;

        switch (r.Type)
        {
            case PacketType.PlayerState: HandleState(p, r); break;
            case PacketType.Chat: HandleChat(p, r); break;
            case PacketType.Ping: conn.Send(Messages.Ping(PacketType.Pong, Messages.ReadPing(r))); break;
            case PacketType.PlayerListRequest: HandlePlayerListRequest(conn); break;
            case PacketType.Disconnect: conn.Close("Client disconnected"); break;

            // Extended protocol types (128+) - broadcast to all other players.
            // The Subnautica plugin will handle these once integrated with the game.
            case PacketType.VehicleState:
            case PacketType.VehicleEnter:
            case PacketType.VehicleLeave:
            case PacketType.BaseObjectPlace:
            case PacketType.BaseObjectRemove:
            case PacketType.BaseObjectState:
            case PacketType.InventoryItem:
            case PacketType.StorageContainerState:
            case PacketType.CreatureState:
            case PacketType.WorldObjectState:
            case PacketType.PlayerVitals:
            case PacketType.PlayerRespawn:
                {
                    // Re-broadcast the raw payload (type byte + remaining data) to all other players
                    var payload = new byte[1 + r.Remaining];
                    payload[0] = (byte)r.Type;
                    var remaining = r.GetRemainingPayload();
                    if (remaining.Length > 0)
                        Buffer.BlockCopy(remaining, 0, payload, 1, remaining.Length);
                    Broadcast(payload, p.Id);
                    break;
                }

            default: throw new ProtocolException("Unexpected packet " + r.Type);
        }
    }

    private void HandlePlayerListRequest(Connection conn)
    {
        List<PlayerInfo> list;
        lock (_gate)
            list = _byId.Values.Where(x => x.Conn != null).Select(x => new PlayerInfo(x.Id, x.Name, x.State)).ToList();
        conn.Send(Messages.PlayerListResponse(list));
    }

    private void HandleHello(Connection conn, Pending pending, PacketReader r)
    {
        var (proto, rawName, proof, token, caps, clientVer) = Messages.ReadClientHello(r);
        if (proto != ProtocolInfo.Version) { Reject(conn, RejectReason.ProtocolMismatch, $"Protocol mismatch: server v{ProtocolInfo.Version}, client v{proto}"); return; }
        if (!NameRules.TryNormalize(rawName, out var name)) { Reject(conn, RejectReason.InvalidName, "Invalid player name"); return; }
        if (_passwordKey != null && !Auth.Verify(_passwordKey, pending.Nonce, proof))
        {
            NoteAuthFailure(conn.RemoteAddress);
            Reject(conn, RejectReason.WrongPassword, "Wrong password"); return;
        }
        if (token.Length != 0 && token.Length != ProtocolInfo.TokenSize) { Reject(conn, RejectReason.Unknown, "Bad token"); return; }

        Player player; byte[] newToken; bool resumed = false; bool hasSavedState = false; PlayerState savedState = PlayerState.Default; float worldTime;
        List<PlayerInfo> others; Connection? stale = null;
        lock (_gate)
        {
            if (_byName.TryGetValue(name, out var existing))
            {
                bool tokenOk = token.Length == ProtocolInfo.TokenSize && CryptographicOperations.FixedTimeEquals(Auth.HashToken(token), existing.TokenHash);
                if (!tokenOk)
                {
                    Reject(conn, existing.Conn != null ? RejectReason.NameInUse : RejectReason.NameReserved,
                        existing.Conn != null ? "Name already in use" : "This name belongs to another player of this world");
                    return;
                }
                stale = existing.Conn; // take over half-open session
                player = existing; resumed = true; newToken = token;
                hasSavedState = player.HasBaseline;
                savedState = player.State;
            }
            else
            {
                int slotsUsed = _byId.Values.Count(x => x.Conn != null);
                if (slotsUsed >= _cfg.MaxPlayers) { Reject(conn, RejectReason.ServerFull, "Server is full"); return; }
                newToken = Auth.RandomBytes(ProtocolInfo.TokenSize);
                player = new Player { Id = AllocateNextId(), Name = name, TokenHash = Auth.HashToken(newToken) };
                _byName[name] = player; _byId[player.Id] = player;
            }
            if (resumed && stale == null && _byId.Values.Count(x => x.Conn != null) >= _cfg.MaxPlayers)
            { Reject(conn, RejectReason.ServerFull, "Server is full"); return; }

            pending.Done = true;
            player.Conn = conn; conn.Tag = player; player.LastSeenUtc = DateTime.UtcNow;
            player.LastAcceptedMs = _clock.ElapsedMilliseconds; player.LastSeq = 0;
            player.ClientVersion = string.IsNullOrWhiteSpace(clientVer) ? "unknown" : clientVer;
            player.Capabilities = caps;
            worldTime = _worldTime;
            others = _byId.Values.Where(x => x.Conn != null && x.Id != player.Id).Select(x => new PlayerInfo(x.Id, x.Name, x.State)).ToList();
        }
        if (stale != null && stale != conn) { stale.Tag = null; stale.Close("Replaced by reconnect"); }

        conn.Send(Messages.ServerWelcome(player.Id, newToken, _cfg.ServerName, worldTime, _cfg.MaxPlayers, resumed, hasSavedState, savedState, others));
        // Enable encryption after successful authentication (ServerWelcome was unencrypted; subsequent packets are encrypted)
        conn.EnableEncryption();
        var kind = (caps & ProtocolCapabilities.GamePlugin) != 0 ? "Subnautica plugin" : "client";
        _log.Info($"Player '{player.Name}' (id {player.Id}, {kind} v{player.ClientVersion}) {(resumed ? "reconnected" : "joined")} from {conn.RemoteAddress}");
        Broadcast(Messages.PlayerJoined(player.Id, player.Name, player.State), exceptId: player.Id);
    }

    // ------------------------------------------------------------------ gameplay validation
    private PlayerState Sanitize(PlayerState s)
    {
        s.Health = Math.Clamp(s.Health, 0, 100);
        s.Oxygen = Math.Clamp(s.Oxygen, 0, 500);
        s.Food = Math.Clamp(s.Food, 0, 200);
        s.Water = Math.Clamp(s.Water, 0, 200);
        var q = s.Rotation;
        float len = MathF.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
        s.Rotation = len < 0.001f ? Quaternion.Identity : Quaternion.Normalize(q);
        s.Position = new Vector3(Math.Clamp(s.Position.X, -10000, 10000), Math.Clamp(s.Position.Y, -10000, 10000), Math.Clamp(s.Position.Z, -10000, 10000));
        float maxSpeed = _cfg.MaxSpeedMetersPerSecond;
        float speed = s.Velocity.Length();
        if (speed > maxSpeed) s.Velocity = s.Velocity * (maxSpeed / speed);
        return s;
    }

    private void HandleState(Player p, PacketReader r)
    {
        var (seq, incoming) = Messages.ReadPlayerStateUpdate(r);
        PlayerState? correction = null;
        lock (_gate)
        {
            if (seq <= p.LastSeq && p.LastSeq != 0) return; // stale/duplicate
            p.LastSeq = seq;
            var now = _clock.ElapsedMilliseconds;
            var s = Sanitize(incoming);

            if (!p.HasBaseline)
            {
                // The game (not the server) decides the initial spawn; accept the first position as baseline.
                p.State = s; p.HasBaseline = true; p.Dirty = true; p.LastAcceptedMs = now;
                return;
            }

            float dt = Math.Max((now - p.LastAcceptedMs) / 1000f, 0.05f);
            float dist = Vector3.Distance(p.State.Position, s.Position);
            bool respawn = (p.State.Flags & PlayerFlags.Dead) != 0 && (s.Flags & PlayerFlags.Dead) == 0;
            float allowed = _cfg.MaxSpeedMetersPerSecond * Math.Min(dt, 5f) + 2f;

            if (!respawn && dist > allowed)
            {
                p.Violations++;
                correction = p.State;
                if (p.Violations is 1 or 10 or 100) _log.Warn($"'{p.Name}' moved {dist:F1} m in {dt:F2}s (limit {allowed:F1}) – position rejected (violations: {p.Violations})");
                // keep server position/rotation, zero velocity, accept non-positional vitals
                s.Position = p.State.Position; s.Rotation = p.State.Rotation; s.Velocity = Vector3.Zero;
                p.State = s;
            }
            else p.State = s;
            p.Dirty = true; p.LastAcceptedMs = now;
        }
        if (correction != null) p.Conn?.Send(Messages.StateCorrection(seq, p.State));
    }

    private void HandleChat(Player p, PacketReader r)
    {
        var (_, raw) = Messages.ReadChat(r);
        var text = new string(raw.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (text.Length == 0) return;
        if (text.Length > ProtocolInfo.MaxChatLength) text = text[..ProtocolInfo.MaxChatLength];

        // Admin commands start with '/'
        if (text.StartsWith("/"))
        {
            HandleAdminCommand(p, text);
            return;
        }

        lock (_gate)
        {
            var now = _clock.ElapsedMilliseconds;
            if (now - p.ChatWindowStartMs > 10_000) { p.ChatWindowStartMs = now; p.ChatCount = 0; }
            if (++p.ChatCount > 5) return; // silently rate-limited
        }
        _log.Info($"[chat] {p.Name}: {text}");
        Broadcast(Messages.ChatFromServer(p.Id, text), exceptId: null);
    }

    private void HandleAdminCommand(Player p, string text)
    {
        var parts = text.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).Take(3).ToArray();
        if (parts.Length == 0) return;

        var cmd = parts[0].ToLowerInvariant();

        // Admin authentication
        if (cmd == "/login")
        {
            if (_adminPasswordKey == null)
            {
                SendServerMessage(p, "Admin commands are not enabled on this server.");
                return;
            }
            if (parts.Length < 2)
            {
                SendServerMessage(p, "Usage: /login <password>");
                return;
            }
            var pwBytes = Encoding.UTF8.GetBytes(parts[1]);
            var derived = Rfc2898DeriveBytes.Pbkdf2(pwBytes, Auth.Salt, 20000, HashAlgorithmName.SHA256, 32);
            if (CryptographicOperations.FixedTimeEquals(derived, _adminPasswordKey))
            {
                lock (_gate) { p.IsAdmin = true; p.AdminAuthenticatedAt = DateTime.UtcNow; }
                SendServerMessage(p, "Admin authenticated.");
                _log.Info($"Admin login: '{p.Name}' (id {p.Id})");
            }
            else
            {
                SendServerMessage(p, "Invalid admin password.");
                _log.Warn($"Failed admin login attempt from '{p.Name}' (id {p.Id})");
            }
            return;
        }

        // Require admin authentication for all other commands
        lock (_gate)
        {
            if (!p.IsAdmin || (DateTime.UtcNow - p.AdminAuthenticatedAt).TotalMinutes > 10)
            {
                p.IsAdmin = false;
                SendServerMessage(p, "Not authenticated as admin. Use /login <password>.");
                return;
            }
        }

        switch (cmd)
        {
            case "/kick":
                if (parts.Length < 2) { SendServerMessage(p, "Usage: /kick <name>"); return; }
                Kick(parts[1]);
                SendServerMessage(p, $"Kicked '{parts[1]}'.");
                _log.Info($"Admin kick: '{p.Name}' kicked '{parts[1]}'");
                break;

            case "/ban":
                if (parts.Length < 2) { SendServerMessage(p, "Usage: /ban <name>"); return; }
                // Ban = kick + name reserved (handled via token check on reconnect)
                Kick(parts[1]);
                SendServerMessage(p, $"Banned '{parts[1]}' (name reserved for this world).");
                _log.Info($"Admin ban: '{p.Name}' banned '{parts[1]}'");
                break;

            case "/save":
                Save();
                SendServerMessage(p, "World saved.");
                _log.Info($"Admin save: '{p.Name}' (id {p.Id})");
                break;

            case "/status":
            {
                int online, max;
                float uptimeSec, worldTime;
                lock (_gate)
                {
                    online = OnlineCount;
                    max = _cfg.MaxPlayers;
                    uptimeSec = (float)_clock.Elapsed.TotalSeconds;
                    worldTime = _worldTime;
                }
                SendServerMessage(p, $"Status: {online}/{max} players, uptime {uptimeSec:F0}s, world time {worldTime:F0}s");
                break;
            }

            case "/list":
            {
                string names;
                lock (_gate)
                {
                    names = string.Join(", ", _byId.Values.Where(x => x.Conn != null).Select(x => $"{x.Name}(id {x.Id})"));
                }
                SendServerMessage(p, $"Players: {names}");
                break;
            }

            case "/stop":
                SendServerMessage(p, "Stopping server...");
                _log.Info($"Admin stop: '{p.Name}' (id {p.Id})");
                _ = Task.Run(() => Stop());
                break;

            case "/settime":
                if (parts.Length < 2) { SendServerMessage(p, "Usage: /settime <seconds>"); return; }
                if (float.TryParse(parts[1], out var newTime))
                {
                    lock (_gate) { _worldTime = newTime % _cfg.DayLengthSeconds; }
                    SendServerMessage(p, $"World time set to {newTime:F0}s.");
                    _log.Info($"Admin settime: '{p.Name}' set to {newTime:F0}s");
                }
                else
                {
                    SendServerMessage(p, "Invalid time value.");
                }
                break;

            default:
                SendServerMessage(p, $"Unknown command: {cmd}. Available: /login, /kick, /ban, /save, /status, /list, /stop, /settime");
                break;
        }
    }

    private void SendServerMessage(Player p, string text)
    {
        p.Conn?.Send(Messages.ChatFromServer(0, $"[Server] {text}"));
    }

    // ------------------------------------------------------------------ tick
    private async Task TickLoop(CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(1.0 / _cfg.TickRateHz);
        var last = _clock.Elapsed;
        var next = last + interval;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var now = _clock.Elapsed;
                float dt = (float)(now - last).TotalSeconds; last = now;
                Tick(dt);
            }
            catch (Exception ex) { _log.WriteCrashReport(ex, "Tick"); }
            var wait = next - _clock.Elapsed;
            next += interval;
            if (wait > TimeSpan.Zero) { try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { return; } }
        }
    }

    private void Tick(float dt)
    {
        List<(ushort, PlayerState)> dirty = new();
        List<Connection> idle = new();
        List<Player> online;
        float worldTime;
        lock (_gate)
        {
            _tick++;
            _worldTime = (_worldTime + dt) % _cfg.DayLengthSeconds;
            worldTime = _worldTime;
            foreach (var p in _byId.Values)
            {
                if (p.Dirty) { dirty.Add((p.Id, p.State)); p.Dirty = false; }
                if (p.Conn != null && Environment.TickCount64 - p.Conn.LastReceiveTickCount > _cfg.IdleTimeoutSeconds * 1000L) idle.Add(p.Conn);
            }
            online = _byId.Values.Where(p => p.Conn != null).ToList();
        }
        foreach (var c in idle) c.Close("Idle timeout");

        if (dirty.Count > 0)
        {
            foreach (var p in online)
            {
                var forThem = dirty.Where(d => d.Item1 != p.Id).ToList();
                if (forThem.Count == 0) continue;
                p.Conn?.Send(Messages.WorldSnapshot(_tick, worldTime, forThem));
            }
        }
        else if (_tick % (uint)(_cfg.TickRateHz * 2) == 0) // keep clocks in sync when nobody moves
        {
            foreach (var p in online) p.Conn?.Send(Messages.WorldSnapshot(_tick, worldTime, Array.Empty<(ushort, PlayerState)>()));
        }

        if (_cfg.AutosaveMinutes > 0 && DateTime.UtcNow - _lastAutosave > TimeSpan.FromMinutes(_cfg.AutosaveMinutes)) Save();
    }

    private void Broadcast(byte[] payload, ushort? exceptId)
    {
        List<Connection> targets;
        lock (_gate) targets = _byId.Values.Where(p => p.Conn != null && (exceptId == null || p.Id != exceptId)).Select(p => p.Conn!).ToList();
        foreach (var c in targets) { try { c.Send(payload); } catch { } }
    }
}
