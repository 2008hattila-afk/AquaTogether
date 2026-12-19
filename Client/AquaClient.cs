using System.Collections.Concurrent;
using System.Net.Sockets;
using AquaTogether.Network;
using AquaTogether.Shared;

namespace AquaTogether.Client;

public enum ClientStatus { Disconnected, Connecting, Authenticating, Connected, Reconnecting }

public sealed record ConnectResult(bool Success, RejectReason? Reason, string Message);

public sealed class RemotePlayer
{
    public ushort Id { get; init; }
    public string Name { get; init; } = "";
    public PlayerState State { get; internal set; }
    public long LastUpdateTickCount { get; internal set; } = Environment.TickCount64;
}

/// <summary>
/// Game-engine independent client speaking AquaTogether Protocol v2.
/// Supports both standalone tools (Launcher, TestClient) and the Subnautica BepInEx plugin.
/// </summary>
public sealed class AquaClient : IDisposable
{
    private readonly ITokenStore _tokens;
    private Connection? _conn;
    private TaskCompletionSource<(byte[] Nonce, bool PwReq, int Proto, ProtocolCapabilities Caps, string ServerVer)>? _challenge;
    private TaskCompletionSource<ConnectResult>? _welcome;
    private string _host = "", _name = "", _password = "";
    private int _port;
    private int _seq;
    private CancellationTokenSource? _lifetime;
    private volatile bool _userDisconnect;
    private int _handshakeDone;
    private int _disconnectRaised;
    private string? _lastServerDisconnectReason;

    public bool AutoReconnect { get; set; } = true;
    public ProtocolCapabilities Capabilities { get; set; } = ProtocolCapabilities.DefaultClient;
    public string ClientVersion { get; set; } = ProtocolInfo.AppVersion;
    public ClientStatus Status { get; private set; } = ClientStatus.Disconnected;
    public ushort LocalId { get; private set; }
    public string ServerName { get; private set; } = "";
    public string ServerVersion { get; private set; } = "";
    public ProtocolCapabilities ServerCapabilities { get; private set; }
    public float WorldTime { get; private set; }
    public int MaxPlayers { get; private set; }
    public bool Resumed { get; private set; }
    public bool HasSavedState { get; private set; }
    public PlayerState SavedState { get; private set; } = PlayerState.Default;
    public int RoundTripMs { get; private set; }
    public ConcurrentDictionary<ushort, RemotePlayer> Players { get; } = new();
    public PlayerState? LastCorrection { get; private set; }

    public event Action<ClientStatus>? StatusChanged;
    public event Action<RemotePlayer>? PlayerJoined;
    public event Action<RemotePlayer>? PlayerLeft;
    public event Action<RemotePlayer>? PlayerUpdated;
    public event Action<string, string>? ChatReceived;          // (sender name, text)
    public event Action<PlayerState>? StateCorrected;            // server rejected our position
    public event Action<string>? Disconnected;

    // Extended protocol events (IDs 128+)
    public event Action<Messages.VehicleState>? VehicleStateReceived;
    public event Action<ushort, ushort>? VehicleEnterReceived;   // (playerId, vehicleId)
    public event Action<ushort, ushort>? VehicleLeaveReceived;   // (playerId, vehicleId)
    public event Action<List<Messages.BaseObjectState>>? BaseObjectStateReceived;
    public event Action<ushort>? BaseObjectRemoveReceived;       // objectId
    public event Action<List<Messages.InventoryItem>>? InventoryItemReceived;
    public event Action<ushort, List<Messages.InventoryItem>>? StorageContainerReceived; // (containerId, items)
    public event Action<List<Messages.CreatureState>>? CreatureStateReceived;
    public event Action<List<Messages.WorldObjectState>>? WorldObjectStateReceived;
    public event Action<ushort, Messages.PlayerVitals>? PlayerVitalsReceived; // (playerId, vitals)
    public event Action<Messages.PlayerRespawn>? PlayerRespawnReceived;

    public AquaClient(ITokenStore? tokens = null) { _tokens = tokens ?? new MemoryTokenStore(); }

    public IReadOnlyList<PlayerInfo> GetPlayersSnapshot()
        => Players.Values.Select(p => new PlayerInfo(p.Id, p.Name, p.State)).ToList();

    private void SetStatus(ClientStatus s) { if (Status == s) return; Status = s; try { StatusChanged?.Invoke(s); } catch { } }

    public async Task<ConnectResult> ConnectAsync(string host, int port, string name, string password, CancellationToken ct = default)
    {
        if (Status != ClientStatus.Disconnected) return new(false, null, "Already connected or connecting");
        _host = host; _port = port; _name = name; _password = password ?? "";
        _userDisconnect = false;
        _lastServerDisconnectReason = null;
        Interlocked.Exchange(ref _disconnectRaised, 0);
        _lifetime?.Dispose();
        _lifetime = new CancellationTokenSource();
        SetStatus(ClientStatus.Connecting);
        var r = await TryConnectOnceAsync(ct);
        if (!r.Success) { _lifetime.Cancel(); SetStatus(ClientStatus.Disconnected); }
        else _ = Task.Run(() => PingLoop(_lifetime!.Token));
        return r;
    }

    private async Task<ConnectResult> TryConnectOnceAsync(CancellationToken ct)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var to = CancellationTokenSource.CreateLinkedTokenSource(ct);
            to.CancelAfter(TimeSpan.FromSeconds(8));
            await tcp.ConnectAsync(_host, _port, to.Token);
        }
        catch (OperationCanceledException) { tcp.Dispose(); return new(false, null, "Connection timed out"); }
        catch (Exception ex) { tcp.Dispose(); return new(false, null, "Cannot connect: " + ex.Message); }

        _challenge = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _welcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _lastServerDisconnectReason = null;
        Interlocked.Exchange(ref _handshakeDone, 0);
        Interlocked.Exchange(ref _disconnectRaised, 0);
        var conn = new Connection(tcp, _password);
        _conn = conn;
        conn.PacketReceived += OnPacket;
        conn.Closed += OnClosed;
        conn.Start();
        SetStatus(ClientStatus.Authenticating);

        try
        {
            var ch = await _challenge.Task.WaitAsync(TimeSpan.FromSeconds(8), ct);
            if (ch.Proto != ProtocolInfo.Version)
            {
                conn.Close("Protocol mismatch");
                return new(false, RejectReason.ProtocolMismatch, $"Protocol mismatch: server v{ch.Proto}, client v{ProtocolInfo.Version}");
            }
            var proof = ch.PwReq ? await Task.Run(() => Auth.ComputeProof(_password, ch.Nonce), ct) : new byte[ProtocolInfo.ProofSize];
            var token = _tokens.Get(_host, _port, _name) ?? Array.Empty<byte>();
            conn.Send(Messages.ClientHello(ProtocolInfo.Version, _name, proof, token, Capabilities, ClientVersion));
            var res = await _welcome.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            if (!res.Success) conn.Close("Login failed");
            return res;
        }
        catch (TimeoutException) { conn.Close("Handshake timeout"); return new(false, null, "Server did not answer (handshake timeout)"); }
        catch (OperationCanceledException) { conn.Close("Cancelled"); return new(false, null, "Cancelled"); }
        catch (Exception ex) { conn.Close("Handshake error"); return new(false, null, ex.Message); }
    }

    public void Disconnect()
    {
        _userDisconnect = true;
        try { _conn?.Send(Messages.Disconnect("Client quit")); } catch { }
        var c = _conn;
        _lifetime?.Cancel();
        if (c != null) _ = c.CloseGracefullyAsync("Client disconnect", 150);
        else SetStatus(ClientStatus.Disconnected);
    }

    public async Task DisconnectAsync()
    {
        _userDisconnect = true;
        try { _conn?.Send(Messages.Disconnect("Client quit")); } catch { }
        var c = _conn;
        _lifetime?.Cancel();
        if (c != null) await c.CloseGracefullyAsync("Client disconnect", 150);
        SetStatus(ClientStatus.Disconnected);
    }

    public void RequestPlayerList()
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.PlayerListRequest());
    }

    public void SendState(PlayerState s)
    {
        if (Status != ClientStatus.Connected) return;
        uint seq = (uint)Interlocked.Increment(ref _seq);
        _conn?.Send(Messages.PlayerStateUpdate(seq, s));
    }

    public void SendChat(string text)
    {
        if (Status != ClientStatus.Connected || string.IsNullOrWhiteSpace(text)) return;
        _conn?.Send(Messages.ChatToServer(text.Length > ProtocolInfo.MaxChatLength ? text[..ProtocolInfo.MaxChatLength] : text));
    }

    // ---- Extended protocol senders (IDs 128+) ----

    public void SendVehicleState(Messages.VehicleState s)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.VehicleStateUpdatePacked(s));
    }

    public void SendVehicleEnter(ushort playerId, ushort vehicleId)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.VehicleEnter(playerId, vehicleId));
    }

    public void SendVehicleLeave(ushort playerId, ushort vehicleId)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.VehicleLeave(playerId, vehicleId));
    }

    public void SendBaseObjectPlace(Messages.BaseObjectState s)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.BaseObjectPlace(s));
    }

    public void SendBaseObjectRemove(ushort objectId)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.BaseObjectRemove(objectId));
    }

    public void SendInventoryItemUpdate(IReadOnlyList<Messages.InventoryItem> items)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.InventoryItemUpdate(items));
    }

    public void SendStorageContainerState(ushort containerId, IReadOnlyList<Messages.InventoryItem> items)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.StorageContainerState(containerId, items));
    }

    public void SendCreatureStateSync(IReadOnlyList<Messages.CreatureState> creatures)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.CreatureStateSync(creatures));
    }

    public void SendWorldObjectStateSync(IReadOnlyList<Messages.WorldObjectState> objects)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.WorldObjectStateSync(objects));
    }

    public void SendPlayerVitalsUpdate(ushort playerId, Messages.PlayerVitals v)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.PlayerVitalsUpdate(playerId, v));
    }

    public void SendPlayerRespawnSync(Messages.PlayerRespawn r)
    {
        if (Status != ClientStatus.Connected) return;
        _conn?.Send(Messages.PlayerRespawnSync(r));
    }

    private void OnPacket(Connection c, PacketReader r)
    {
        switch (r.Type)
        {
            case PacketType.ServerChallenge:
                var ch = Messages.ReadServerChallenge(r);
                ServerName = ch.ServerName;
                ServerCapabilities = ch.Capabilities;
                ServerVersion = ch.ServerVersion;
                _challenge?.TrySetResult((ch.Nonce, ch.PasswordRequired, ch.Protocol, ch.Capabilities, ch.ServerVersion));
                break;
            case PacketType.ServerReject:
                var rj = Messages.ReadServerReject(r);
                _welcome?.TrySetResult(new(false, rj.Reason, rj.Message));
                break;
            case PacketType.ServerWelcome:
                var w = Messages.ReadServerWelcome(r);
                LocalId = w.Id; ServerName = w.ServerName; WorldTime = w.WorldTime; MaxPlayers = w.MaxPlayers; Resumed = w.Resumed;
                HasSavedState = w.HasSavedState; SavedState = w.SavedState;
                try { _tokens.Set(_host, _port, _name, w.Token); } catch { }
                Players.Clear();
                foreach (var o in w.Others) Players[o.Id] = new RemotePlayer { Id = o.Id, Name = o.Name, State = o.State, LastUpdateTickCount = Environment.TickCount64 };
                Interlocked.Exchange(ref _handshakeDone, 1);
                SetStatus(ClientStatus.Connected);
                // Enable encryption after successful authentication (handshake packets were unencrypted)
                _conn?.EnableEncryption();
                _welcome?.TrySetResult(new(true, null, w.Resumed ? "Reconnected to existing player slot" : "Joined"));
                foreach (var o in Players.Values) Raise(() => PlayerJoined?.Invoke(o));
                break;
            case PacketType.PlayerJoined:
                var pj = Messages.ReadPlayerJoined(r);
                var rp = new RemotePlayer { Id = pj.Id, Name = pj.Name, State = pj.State, LastUpdateTickCount = Environment.TickCount64 };
                Players[pj.Id] = rp; Raise(() => PlayerJoined?.Invoke(rp));
                break;
            case PacketType.PlayerLeft:
                var id = Messages.ReadPlayerLeft(r);
                if (Players.TryRemove(id, out var gone)) Raise(() => PlayerLeft?.Invoke(gone));
                break;
            case PacketType.PlayerListResponse:
                var list = Messages.ReadPlayerListResponse(r);
                var present = new HashSet<ushort>();
                foreach (var pi in list)
                {
                    if (pi.Id == LocalId) continue;
                    present.Add(pi.Id);
                    if (Players.TryGetValue(pi.Id, out var existing))
                    {
                        existing.State = pi.State;
                        existing.LastUpdateTickCount = Environment.TickCount64;
                        Raise(() => PlayerUpdated?.Invoke(existing));
                    }
                    else
                    {
                        var added = new RemotePlayer { Id = pi.Id, Name = pi.Name, State = pi.State, LastUpdateTickCount = Environment.TickCount64 };
                        Players[pi.Id] = added;
                        Raise(() => PlayerJoined?.Invoke(added));
                    }
                }
                foreach (var kv in Players.Keys.ToList())
                    if (!present.Contains(kv) && Players.TryRemove(kv, out var removed))
                        Raise(() => PlayerLeft?.Invoke(removed));
                break;
            case PacketType.WorldSnapshot:
                var snap = Messages.ReadWorldSnapshot(r);
                WorldTime = snap.WorldTime;
                foreach (var (pid, st) in snap.Players)
                    if (Players.TryGetValue(pid, out var pl))
                    {
                        pl.State = st;
                        pl.LastUpdateTickCount = Environment.TickCount64;
                        Raise(() => PlayerUpdated?.Invoke(pl));
                    }
                break;
            case PacketType.StateCorrection:
                var corr = Messages.ReadStateCorrection(r);
                LastCorrection = corr.State; Raise(() => StateCorrected?.Invoke(corr.State));
                break;
            case PacketType.Chat:
                var (sid, text) = Messages.ReadChat(r);
                var who = sid == LocalId ? _name : Players.TryGetValue(sid, out var sp) ? sp.Name : "?";
                Raise(() => ChatReceived?.Invoke(who, text));
                break;
            case PacketType.Pong:
                var stamp = Messages.ReadPing(r);
                RoundTripMs = (int)Math.Max(0, (System.Diagnostics.Stopwatch.GetTimestamp() - stamp) * 1000 / System.Diagnostics.Stopwatch.Frequency);
                break;
            case PacketType.Disconnect:
                _lastServerDisconnectReason = Messages.ReadDisconnect(r);
                RaiseDisconnectedOnce(_lastServerDisconnectReason);
                break;

            // ---- Extended protocol types (IDs 128+) ----
            case PacketType.VehicleState:
                Raise(() => VehicleStateReceived?.Invoke(Messages.ReadVehicleState(r)));
                break;
            case PacketType.VehicleEnter:
            {
                var (pid, vid) = Messages.ReadVehicleEnter(r);
                Raise(() => VehicleEnterReceived?.Invoke(pid, vid));
                break;
            }
            case PacketType.VehicleLeave:
            {
                var (pid, vid) = Messages.ReadVehicleLeave(r);
                Raise(() => VehicleLeaveReceived?.Invoke(pid, vid));
                break;
            }
            case PacketType.BaseObjectState:
                Raise(() => BaseObjectStateReceived?.Invoke(Messages.ReadBaseObjectState(r)));
                break;
            case PacketType.BaseObjectPlace:
                // BaseObjectPlace carries the same BaseObjectState payload; treat as a state sync
                Raise(() => BaseObjectStateReceived?.Invoke(new List<Messages.BaseObjectState> { Messages.ReadBaseObjectPlace(r) }));
                break;
            case PacketType.BaseObjectRemove:
                Raise(() => BaseObjectRemoveReceived?.Invoke(Messages.ReadBaseObjectRemove(r)));
                break;
            case PacketType.InventoryItem:
                Raise(() => InventoryItemReceived?.Invoke(Messages.ReadInventoryItemUpdate(r)));
                break;
            case PacketType.StorageContainerState:
            {
                var (cid, items) = Messages.ReadStorageContainerState(r);
                Raise(() => StorageContainerReceived?.Invoke(cid, items));
                break;
            }
            case PacketType.CreatureState:
                Raise(() => CreatureStateReceived?.Invoke(Messages.ReadCreatureStateSync(r)));
                break;
            case PacketType.WorldObjectState:
                Raise(() => WorldObjectStateReceived?.Invoke(Messages.ReadWorldObjectStateSync(r)));
                break;
            case PacketType.PlayerVitals:
            {
                var (pid, v) = Messages.ReadPlayerVitals(r);
                Raise(() => PlayerVitalsReceived?.Invoke(pid, v));
                break;
            }
            case PacketType.PlayerRespawn:
                Raise(() => PlayerRespawnReceived?.Invoke(Messages.ReadPlayerRespawn(r)));
                break;

            default: throw new ProtocolException("Unexpected packet " + r.Type);
        }
    }

    private void RaiseDisconnectedOnce(string reason)
    {
        if (Interlocked.Exchange(ref _disconnectRaised, 1) == 0)
            Raise(() => Disconnected?.Invoke(reason));
    }

    private static void Raise(Action a) { try { a(); } catch { /* subscriber errors must not kill the network thread */ } }

    private void OnClosed(Connection c, string reason)
    {
        if (c != _conn) return;
        bool wasConnected = Volatile.Read(ref _handshakeDone) == 1;
        _welcome?.TrySetResult(new(false, null, "Connection closed: " + reason));
        _challenge?.TrySetException(new IOException(reason));
        if (!wasConnected) return;
        Players.Clear();
        if (_userDisconnect || !AutoReconnect)
        {
            _lifetime?.Cancel();
            SetStatus(ClientStatus.Disconnected);
            RaiseDisconnectedOnce(_lastServerDisconnectReason ?? reason);
            return;
        }
        _ = Task.Run(ReconnectLoop);
    }

    private async Task ReconnectLoop()
    {
        SetStatus(ClientStatus.Reconnecting);
        var ct = _lifetime?.Token ?? CancellationToken.None;
        int delay = 1000;
        for (int attempt = 1; attempt <= 30 && !ct.IsCancellationRequested && !_userDisconnect; attempt++)
        {
            try { await Task.Delay(delay, ct); } catch { break; }
            var r = await TryConnectOnceAsync(ct);
            if (r.Success) return;
            if (r.Reason is RejectReason.WrongPassword or RejectReason.ProtocolMismatch or RejectReason.NameReserved or RejectReason.InvalidName) break;
            SetStatus(ClientStatus.Reconnecting);
            delay = Math.Min(delay * 2, 10_000);
        }
        _lifetime?.Cancel();
        SetStatus(ClientStatus.Disconnected);
        RaiseDisconnectedOnce(_lastServerDisconnectReason ?? "Reconnect failed");
    }

    private async Task PingLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(3000, ct); } catch { return; }
            if (Status == ClientStatus.Connected)
                _conn?.Send(Messages.Ping(PacketType.Ping, System.Diagnostics.Stopwatch.GetTimestamp()));
        }
    }

    public void Dispose() { _userDisconnect = true; _lifetime?.Cancel(); _conn?.Dispose(); }
}
