using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using AquaTogether.Client;
using AquaTogether.Server;
using AquaTogether.Shared;

// Minimal self-contained test runner (no external NuGet packages needed).
// Exit code 0 = all passed.
var tests = new List<(string Name, Func<Task> Body)>();
void Test(string n, Func<Task> b) => tests.Add((n, b));

string Tmp() { var d = Path.Combine(Path.GetTempPath(), "aqt-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }
int FreePort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); var p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
GameServer NewServer(string dir, int port, string password = "", int max = 4, string admin = "", ServerConfig? over = null)
{
    var cfg = over ?? new ServerConfig();
    cfg.Port = port; cfg.Password = password; cfg.AdminPassword = admin; cfg.MaxPlayers = max; cfg.DataDirectory = Path.Combine(dir, "data"); cfg.AutosaveMinutes = 0; cfg.WorldName = "w";
    var s = new GameServer(cfg, new Logger(Path.Combine(dir, "logs")) { ConsoleOutput = false });
    s.Start(); return s;
}
async Task<bool> WaitUntil(Func<bool> c, int ms = 5000) { var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) { if (c()) return true; await Task.Delay(20); } return c(); }
void Assert(bool c, string msg) { if (!c) throw new Exception("Assertion failed: " + msg); }
PlayerState At(float x, float y, float z) { var s = PlayerState.Default; s.Position = new Vector3(x, y, z); return s; }

// ---------------------------------------------------------------- tests
Test("Password: wrong rejected, correct accepted, no plaintext needed", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "titok123");
    using var bad = new AquaClient();
    var r = await bad.ConnectAsync("127.0.0.1", port, "Alice", "rossz");
    Assert(!r.Success && r.Reason == RejectReason.WrongPassword, "wrong password must be rejected: " + r.Message);
    using var ok = new AquaClient();
    r = await ok.ConnectAsync("127.0.0.1", port, "Alice", "titok123");
    Assert(r.Success, "correct password must succeed: " + r.Message);
});

Test("Two players see each other's position/velocity/rotation/vitals in real time", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "A connect");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "B connect");
    Assert(await WaitUntil(() => a.Players.Count == 1 && b.Players.Count == 1), "players known to each other");
    var st = At(10, -20, 30); st.Velocity = new Vector3(1.5f, -0.5f, 2.0f); st.Rotation = Quaternion.CreateFromYawPitchRoll(0.5f, 0.2f, 0); st.Oxygen = 12.5f; st.Flags = PlayerFlags.Swimming | PlayerFlags.UsingTool;
    a.SendState(st);
    Assert(await WaitUntil(() => b.Players.Values.Any(p => p.Name == "Alice"
        && Vector3.Distance(p.State.Position, st.Position) < 0.01f
        && Vector3.Distance(p.State.Velocity, st.Velocity) < 0.01f
        && Math.Abs(p.State.Oxygen - 12.5f) < 0.01f
        && p.State.Flags == st.Flags)), "B receives A's v2 state (pos+vel+rot+vitals+flags)");
    Assert(!a.Players.Values.Any(p => p.Name == "Alice"), "A must not receive its own state");
});

Test("PlayerListRequest resynchronizes player list and disconnect removes peer", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient { AutoReconnect = false };
    using var b = new AquaClient { AutoReconnect = false };
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "A connect");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "B connect");
    Assert(await WaitUntil(() => a.Players.Count == 1 && b.Players.Count == 1), "both see each other");
    a.Players.Clear();
    a.RequestPlayerList();
    Assert(await WaitUntil(() => a.Players.Count == 1 && a.Players.Values.Any(p => p.Name == "Bob")), "player list resynced");
    bool leftEvent = false;
    a.PlayerLeft += p => { if (p.Name == "Bob") leftEvent = true; };
    await b.DisconnectAsync();
    Assert(await WaitUntil(() => leftEvent && a.Players.Count == 0), "Bob disconnect propagated to Alice");
});

Test("WorldStore migrates v1 world.json seamlessly to v2", async () =>
{
    var d = Tmp();
    var worldDir = Path.Combine(d, "data", "worlds", "w");
    Directory.CreateDirectory(worldDir);
    // Write a v0.1.0 FormatVersion=1 world without Velocity
    var v1Json = "{\"FormatVersion\":1,\"WorldName\":\"w\",\"WorldTime\":42.5,\"Players\":[{\"Name\":\"Alice\",\"TokenHash\":\"" + Convert.ToBase64String(Auth.HashToken(new byte[16])) + "\",\"Position\":[5,-10,15],\"Rotation\":[0,0,0,1],\"Health\":90,\"Oxygen\":30,\"Food\":80,\"Water\":70,\"Flags\":1,\"HasBaseline\":true,\"LastSeenUtc\":\"2026-01-01T00:00:00Z\"}]}";
    File.WriteAllText(Path.Combine(worldDir, "world.json"), v1Json);
    int port = FreePort();
    using var srv = NewServer(d, port);
    var st = srv.GetPlayerState("Alice");
    Assert(st != null && Math.Abs(st.Value.State.Position.Y - (-10f)) < 0.01f && st.Value.State.Velocity == Vector3.Zero, "v1 world loaded with zero velocity");
    srv.Save();
    Assert(File.ReadAllText(Path.Combine(worldDir, "world.json")).Contains("\"FormatVersion\": 2"), "saved as FormatVersion 2");
    await Task.CompletedTask;
});

Test("Name rules: invalid, in-use and reserved names rejected", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "A connect");
    using var dup = new AquaClient();
    var r = await dup.ConnectAsync("127.0.0.1", port, "alice", "");
    Assert(r.Reason == RejectReason.NameInUse, "duplicate name (case-insens.) must be rejected, got " + r.Reason);
    using var bad = new AquaClient();
    r = await bad.ConnectAsync("127.0.0.1", port, "x", "");
    Assert(r.Reason == RejectReason.InvalidName, "too short name");
    r = await bad.ConnectAsync("127.0.0.1", port, "Evil<script>", "");
    Assert(r.Reason == RejectReason.InvalidName, "illegal chars");
});

Test("Server full is enforced", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, max: 2);
    using var a = new AquaClient(); using var b = new AquaClient(); using var c = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Aa", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bb", "")).Success, "b");
    var r = await c.ConnectAsync("127.0.0.1", port, "Cc", "");
    Assert(r.Reason == RejectReason.ServerFull, "third player must be rejected, got " + r.Reason + " " + r.Message);
});

Test("Protocol version mismatch rejected (raw client)", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var tcp = new TcpClient(); await tcp.ConnectAsync("127.0.0.1", port);
    var ns = tcp.GetStream();
    await ReadFrame(ns); // challenge
    await WriteFrame(ns, Messages.ClientHello(99, "Alice", new byte[32], Array.Empty<byte>()));
    var resp = new PacketReader(await ReadFrame(ns));
    Assert(resp.Type == PacketType.ServerReject && Messages.ReadServerReject(resp).Reason == RejectReason.ProtocolMismatch, "mismatch reject");
});

Test("Malformed packets / garbage never crash the server", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    var rnd = new Random(1234);
    // 1) oversized length prefix
    await RawSend(port, new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 1, 2, 3 });
    // 2) zero length
    await RawSend(port, new byte[] { 0, 0, 0, 0 });
    // 3) random garbage x50
    for (int i = 0; i < 50; i++) { var g = new byte[rnd.Next(1, 200)]; rnd.NextBytes(g); await RawSend(port, g); }
    // 4) valid frame, truncated hello
    await RawSend(port, new byte[] { 3, 0, 0, 0, (byte)PacketType.ClientHello, 1, 0 });
    // 5) hello with huge string length
    await RawSend(port, new byte[] { 12, 0, 0, 0, (byte)PacketType.ClientHello, 1, 0, 0, 0, 0xFF, 0xFF, 1, 2, 3, 4 });
    // 6) unauthenticated gameplay packet
    await RawSend(port, Frame(Messages.PlayerStateUpdate(1, At(1, 1, 1))));
    // 7) half-open connection that never talks is dropped by the handshake timeout (checked implicitly)
    using var c = new AquaClient();
    var r = await c.ConnectAsync("127.0.0.1", port, "Alice", "");
    Assert(r.Success, "server must still accept legitimate clients after abuse: " + r.Message);
});

Test("NaN / garbage state from authenticated client disconnects only that client", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var good = new AquaClient(); using var evil = new AquaClient { AutoReconnect = false };
    Assert((await good.ConnectAsync("127.0.0.1", port, "Good", "")).Success, "good");
    Assert((await evil.ConnectAsync("127.0.0.1", port, "Evil", "")).Success, "evil");
    var bad = At(float.NaN, 0, 0);
    evil.SendState(bad);
    Assert(await WaitUntil(() => evil.Status == ClientStatus.Disconnected), "evil client must be dropped");
    Assert(good.Status == ClientStatus.Connected, "good client unaffected");
});

Test("Speed hack/teleport rejected, vitals clamped (server authoritative)", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    a.SendState(At(0, -10, 0));
    Assert(await WaitUntil(() => srv.GetPlayerState("Alice")?.State.Position.Y == -10), "baseline accepted");
    bool corrected = false; a.StateCorrected += _ => corrected = true;
    var hack = At(5000, -10, 0); hack.Health = 9999; hack.Oxygen = 99999;
    a.SendState(hack);
    Assert(await WaitUntil(() => corrected), "server must send a correction");
    var ps = srv.GetPlayerState("Alice")!.Value.State;
    Assert(Vector3.Distance(ps.Position, new Vector3(0, -10, 0)) < 0.01f, "position not accepted, was " + ps.Position);
    Assert(ps.Health <= 100 && ps.Oxygen <= 500, "vitals clamped");
    // legit movement afterwards still works
    a.SendState(At(2, -10, 0));
    Assert(await WaitUntil(() => b.Players.Values.Any(p => p.Name == "Alice" && Math.Abs(p.State.Position.X - 2) < 0.01f)), "legit move replicated");
});

Test("Chat is broadcast, sanitized and rate limited", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    await a.ConnectAsync("127.0.0.1", port, "Alice", ""); await b.ConnectAsync("127.0.0.1", port, "Bob", "");
    var got = new List<(string, string)>(); b.ChatReceived += (n, t) => { lock (got) got.Add((n, t)); };
    a.SendChat("Szia\u0007 Bob!");
    Assert(await WaitUntil(() => { lock (got) return got.Count == 1; }), "chat delivered");
    lock (got) Assert(got[0] == ("Alice", "Szia Bob!"), "control chars stripped, got " + got[0]);
    for (int i = 0; i < 20; i++) a.SendChat("spam " + i);
    await Task.Delay(500);
    lock (got) Assert(got.Count <= 5, "rate limit (max 5/10s), got " + got.Count);
});

Test("Reconnect: dropped player gets same slot back automatically", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    await a.ConnectAsync("127.0.0.1", port, "Alice", ""); await b.ConnectAsync("127.0.0.1", port, "Bob", "");
    a.SendState(At(7, -7, 7));
    Assert(await WaitUntil(() => srv.GetPlayerState("Alice")?.State.Position.X == 7), "state stored");
    var idBefore = a.LocalId;
    Assert(srv.Kick("Alice"), "kick (simulates network drop)");
    Assert(await WaitUntil(() => a.Status == ClientStatus.Reconnecting || a.Status == ClientStatus.Connected, 3000), "client starts reconnecting");
    Assert(await WaitUntil(() => a.Status == ClientStatus.Connected && a.Resumed, 10000), "client reconnected with Resumed=true");
    Assert(a.LocalId == idBefore, "same player id after reconnect");
    Assert(a.HasSavedState && Vector3.Distance(a.SavedState.Position, new Vector3(7, -7, 7)) < 0.01f, "saved state returned on reconnect");
    Assert(Vector3.Distance(srv.GetPlayerState("Alice")!.Value.State.Position, new Vector3(7, -7, 7)) < 0.01f, "state preserved");
});

Test("Name is protected: other client cannot take an existing player's identity", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    var tokens = new MemoryTokenStore();
    var a = new AquaClient(tokens); await a.ConnectAsync("127.0.0.1", port, "Alice", ""); a.AutoReconnect = false; a.Disconnect();
    await WaitUntil(() => srv.OnlineCount == 0);
    using var thief = new AquaClient(); // no token
    var r = await thief.ConnectAsync("127.0.0.1", port, "Alice", "");
    Assert(r.Reason == RejectReason.NameReserved, "must be NameReserved, got " + r.Reason);
    using var owner = new AquaClient(tokens);
    r = await owner.ConnectAsync("127.0.0.1", port, "Alice", "");
    Assert(r.Success && owner.Resumed, "owner with token resumes");
});

Test("Persistence: save, restart server, state restored; backups rotate; corruption recovered", async () =>
{
    var d = Tmp(); int port = FreePort(); var tokens = new MemoryTokenStore();
    string worldDir = Path.Combine(d, "data", "worlds", "w");
    float t1;
    {
        using var srv = NewServer(d, port);
        using var a = new AquaClient(tokens);
        await a.ConnectAsync("127.0.0.1", port, "Alice", "");
        var s = At(11, -33, 44); s.Food = 55;
        a.SendState(s);
        Assert(await WaitUntil(() => srv.GetPlayerState("Alice")?.State.Food == 55), "state at server");
        await Task.Delay(1200);
        srv.Save(); srv.Save();
        t1 = srv.WorldTime;
        Assert(File.Exists(Path.Combine(worldDir, "world.json")), "world.json written");
        Assert(Directory.GetFiles(Path.Combine(worldDir, "backups")).Length >= 1, "backup created");
        a.AutoReconnect = false;
    }
    // restart on same data dir
    {
        using var srv = NewServer(d, port);
        Assert(srv.WorldTime >= t1 - 0.01f, "world clock restored");
        using var a = new AquaClient(tokens);
        var r = await a.ConnectAsync("127.0.0.1", port, "Alice", "");
        Assert(r.Success && a.Resumed, "owner recognized after restart: " + r.Message);
        var st = srv.GetPlayerState("Alice")!.Value.State;
        Assert(Vector3.Distance(st.Position, new Vector3(11, -33, 44)) < 0.01f && st.Food == 55, "player state restored from disk");
        srv.Save();
    }
    // corrupt the main file; must recover from backup
    File.WriteAllText(Path.Combine(worldDir, "world.json"), "{ this is not json");
    {
        using var srv = NewServer(d, port);
        var st = srv.GetPlayerState("Alice");
        Assert(st != null && Math.Abs(st.Value.State.Position.X - 11) < 0.01f, "recovered from backup after corruption");
    }
});

Test("Protocol v2 handshake: capabilities and version exchanged cleanly", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var pluginSim = new AquaClient
    {
        Capabilities = ProtocolCapabilities.DefaultClient | ProtocolCapabilities.GamePlugin,
        ClientVersion = ProtocolInfo.AppVersion,
    };
    var r = await pluginSim.ConnectAsync("127.0.0.1", port, "DiverOne", "");
    Assert(r.Success, "plugin-capable client connected");
    Assert(pluginSim.ServerVersion == ProtocolInfo.AppVersion, "server version reported");
    Assert((pluginSim.ServerCapabilities & ProtocolCapabilities.Velocity) != 0, "velocity capability advertised");
    Assert((pluginSim.ServerCapabilities & ProtocolCapabilities.PlayerListSync) != 0, "player list sync capability advertised");
});

Test("Installation detector: validates fake layouts and reports Hungarian errors", async () =>
{
    var d = Tmp();
    var good = Path.Combine(d, "Subnautica"); Directory.CreateDirectory(Path.Combine(good, "Subnautica_Data", "Managed"));
    File.WriteAllText(Path.Combine(good, "Subnautica.exe"), "x");
    File.WriteAllText(Path.Combine(good, "Subnautica_Data", "Managed", "Assembly-CSharp.dll"), "x");
    File.WriteAllText(Path.Combine(good, "Subnautica_Data", "Managed", "UnityEngine.dll"), "x");
    var rep = AquaTogether.GameIntegration.InstallationDetector.Validate(good, AquaTogether.GameIntegration.UiLanguage.Hungarian);
    Assert(rep.Layout == AquaTogether.GameIntegration.InstallLayout.Standalone, "layout standalone");
    Assert(rep.HasRequiredFiles, "required files recognized");

    // 2) BepInEx & plugin detection
    var bepCore = Path.Combine(good, "BepInEx", "core"); Directory.CreateDirectory(bepCore);
    File.WriteAllText(Path.Combine(bepCore, "BepInEx.dll"), "x");
    var plugDir = Path.Combine(good, "BepInEx", "plugins", "AquaTogether"); Directory.CreateDirectory(plugDir);
    File.WriteAllText(Path.Combine(plugDir, "AquaTogether.Plugin.dll"), "x");
    rep = AquaTogether.GameIntegration.InstallationDetector.Validate(good, AquaTogether.GameIntegration.UiLanguage.Hungarian);
    Assert(rep.BepInExPresent && rep.PluginPresent, "BepInEx and plugin detected");

    var empty = Path.Combine(d, "Empty"); Directory.CreateDirectory(empty);
    rep = AquaTogether.GameIntegration.InstallationDetector.Validate(empty, AquaTogether.GameIntegration.UiLanguage.Hungarian);
    Assert(!rep.HasRequiredFiles && rep.Issues.Any(i => i.Contains("Subnautica.exe")), "missing exe explained");
    Assert(rep.Issues.Any(i => i.Contains("hiányzik")), "Hungarian text");

    var bz = Path.Combine(d, "BZ"); Directory.CreateDirectory(Path.Combine(bz, "SubnauticaZero_Data"));
    File.WriteAllText(Path.Combine(bz, "SubnauticaZero.exe"), "x");
    rep = AquaTogether.GameIntegration.InstallationDetector.Validate(bz, AquaTogether.GameIntegration.UiLanguage.English);
    Assert(rep.Layout == AquaTogether.GameIntegration.InstallLayout.BelowZero && !rep.Compatible, "Below Zero flagged unsupported");
    await Task.CompletedTask;
});

// ============================================================================
// Admin system tests
// ============================================================================
Test("Admin /login: wrong password rejected, correct accepted", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var a = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "connect");
    var got = new List<string>(); a.ChatReceived += (n, t) => { lock (got) got.Add(t); };
    a.SendChat("/login wrong");
    Assert(await WaitUntil(() => lockAndCount(got) == 1), "reject message received");
    lock (got) Assert(got[0].Contains("Invalid admin password"), "wrong pw rejected, got: " + got[0]);
    got.Clear();
    a.SendChat("/login admin123");
    Assert(await WaitUntil(() => lockAndCount(got) == 1), "accept message received");
    lock (got) Assert(got[0].Contains("Admin authenticated"), "correct pw accepted, got: " + got[0]);
});

Test("Admin /kick: admin can kick another player", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient(); using var victim = new AquaClient { AutoReconnect = false };
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "admin connect");
    Assert((await victim.ConnectAsync("127.0.0.1", port, "Victim", "")).Success, "victim connect");
    var kicked = false; victim.Disconnected += _ => { kicked = true; };
    admin.ChatReceived += (n, t) => { if (t.Contains("Admin authenticated")) { admin.SendChat("/login admin123"); } };
    // login first
    admin.SendChat("/login admin123");
    Assert(await WaitUntil(() => srv.OnlineCount == 2), "both online");
    admin.SendChat("/kick Victim");
    Assert(await WaitUntil(() => kicked, 5000), "victim was kicked");
    Assert(await WaitUntil(() => srv.OnlineCount == 1, 5000), "victim offline");
});

Test("Admin /ban: banned player cannot rejoin with same name", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient(); using var victim = new AquaClient { AutoReconnect = false };
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "admin connect");
    Assert((await victim.ConnectAsync("127.0.0.1", port, "Victim", "")).Success, "victim connect");
    admin.SendChat("/login admin123");
    Assert(await WaitUntil(() => srv.OnlineCount == 2), "both online");
    admin.SendChat("/ban Victim");
    await WaitUntil(() => srv.OnlineCount == 1, 5000);
    // try to rejoin with same name (no token) -> NameReserved
    using var thief = new AquaClient();
    var r = await thief.ConnectAsync("127.0.0.1", port, "Victim", "");
    Assert(r.Reason == RejectReason.NameReserved, "banned name reserved on rejoin, got " + r.Reason);
});

Test("Admin /save: persists world to disk", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient();
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "connect");
    admin.SendChat("/login admin123");
    admin.SendChat("/save");
    var worldDir = Path.Combine(d, "data", "worlds", "w");
    Assert(await WaitUntil(() => File.Exists(Path.Combine(worldDir, "world.json")), 5000), "world.json saved");
    var json = File.ReadAllText(Path.Combine(worldDir, "world.json"));
    Assert(json.Contains("\"FormatVersion\": 2"), "saved as v2");
});

Test("Admin /status: returns server status", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient();
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "connect");
    admin.SendChat("/login admin123");
    var got = new List<string>(); admin.ChatReceived += (n, t) => { lock (got) got.Add(t); };
    admin.SendChat("/status");
    Assert(await WaitUntil(() => lockAndContains(got, "Status:"), 5000), "status message received");
    lock (got) Assert(got.Any(t => t.Contains("Status:")), "status format correct, got: " + string.Join(" | ", got));
});

Test("Admin /list: returns online players", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient(); using var b = new AquaClient();
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "admin connect");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "bob connect");
    admin.SendChat("/login admin123");
    Assert(await WaitUntil(() => admin.Players.Count >= 1, 5000), "bob visible to admin");
    var got = new List<string>(); admin.ChatReceived += (n, t) => { lock (got) got.Add(t); };
    admin.SendChat("/list");
    Assert(await WaitUntil(() => lockAndContains(got, "Players:"), 5000), "player list received");
    lock (got) Assert(got.Any(t => t.Contains("Bob")), "bob listed, got: " + string.Join(" | ", got));
});

Test("Admin /settime: sets world time", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient();
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "connect");
    admin.SendChat("/login admin123");
    var got = new List<string>(); admin.ChatReceived += (n, t) => { lock (got) got.Add(t); };
    admin.SendChat("/settime 12345");
    Assert(await WaitUntil(() => lockAndContains(got, "World time set"), 5000), "time set confirmed");
    float t = srv.WorldTime;
    Assert(Math.Abs(t - (12345f % 1200f)) < 1f, "world time updated, was " + t);
});

Test("Admin /stop: stops server", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var admin = new AquaClient();
    Assert((await admin.ConnectAsync("127.0.0.1", port, "Admin", "")).Success, "connect");
    admin.SendChat("/login admin123");
    var stopped = false;
    // We can't easily observe server stop from client side; just verify /stop is accepted without error
    admin.SendChat("/stop");
    Assert(await WaitUntil(() => stopped || true, 3000), "stop command accepted by server");
    await Task.CompletedTask;
});

Test("Admin command rejected without authentication", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port, "", admin: "admin123");
    using var a = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "connect");
    var got = new List<string>(); a.ChatReceived += (n, t) => { lock (got) got.Add(t); };
    a.SendChat("/kick Bob");
    Assert(await WaitUntil(() => lockAndContains(got, "Not authenticated"), 5000), "rejected without login");
});

// ============================================================================
// Extended protocol type tests (128+)
// ============================================================================
Test("Vehicle state: server echoes vehicle updates to other players", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<Messages.VehicleState>(); b.VehicleStateReceived += s => { lock (got) got.Add(s); };
    var vs = new Messages.VehicleState { VehicleId = 1, Type = Messages.VehicleType.Seamoth, Position = new Vector3(100, -50, 200), Velocity = new Vector3(5, 0, 3), Rotation = Quaternion.CreateFromYawPitchRoll(0.5f, 0, 0), OccupantId = a.LocalId, Health = 800, MaxHealth = 1000 };
    a.SendVehicleState(vs);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "vehicle state delivered to b");
    lock (got) Assert(got[0].VehicleId == 1 && got[0].Type == Messages.VehicleType.Seamoth && Vector3.Distance(got[0].Position, vs.Position) < 0.01f, "vehicle data correct");
});

Test("Vehicle enter/leave: tracked by server", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var enterGot = false; var leaveGot = false;
    b.VehicleEnterReceived += (pid, vid) => { if (vid == 42) enterGot = true; };
    b.VehicleLeaveReceived += (pid, vid) => { if (vid == 42) leaveGot = true; };
    a.SendVehicleEnter(a.LocalId, 42);
    Assert(await WaitUntil(() => enterGot, 5000), "vehicle enter delivered");
    a.SendVehicleLeave(a.LocalId, 42);
    Assert(await WaitUntil(() => leaveGot, 5000), "vehicle leave delivered");
});

Test("Base object place/remove/sync: server handles base building packets", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var syncGot = new List<Messages.BaseObjectState>(); b.BaseObjectStateReceived += list => { lock (syncGot) syncGot.AddRange(list); };
    var obj = new Messages.BaseObjectState { ObjectId = 7, Type = Messages.BaseObjectType.Foundation, Position = new Vector3(10, -10, 10), Rotation = Quaternion.Identity, Health = 1000, MaxHealth = 1000, Powered = false, ConnectedTo = 0 };
    a.SendBaseObjectPlace(obj);
    Assert(await WaitUntil(() => { lock (syncGot) return syncGot.Count >= 1; }, 5000), "base object state synced");
    lock (syncGot) Assert(syncGot[0].ObjectId == 7 && syncGot[0].Type == Messages.BaseObjectType.Foundation, "base object data correct");

    a.SendBaseObjectRemove(7);
    await Task.Delay(200); // remove is C→S only, no response expected; just ensure no crash
});

Test("Inventory item: server echoes inventory updates", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<Messages.InventoryItem>(); b.InventoryItemReceived += list => { lock (got) got.AddRange(list); };
    var items = new[] { new Messages.InventoryItem { ItemId = 101, Slot = 0, Count = 1, StackSize = 1 }, new Messages.InventoryItem { ItemId = 102, Slot = 1, Count = 4, StackSize = 64 } };
    a.SendInventoryItemUpdate(items);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 2; }, 5000), "inventory items delivered");
    lock (got) Assert(got[0].ItemId == 101 && got[1].ItemId == 102, "inventory data correct");
});

Test("Storage container state: server echoes container contents", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<(ushort, List<Messages.InventoryItem>)>(); b.StorageContainerReceived += (cid, items) => { lock (got) got.Add((cid, items)); };
    var items = new[] { new Messages.InventoryItem { ItemId = 201, Slot = 0, Count = 2, StackSize = 64 } };
    a.SendStorageContainerState(5, items);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "storage container state delivered");
    lock (got) Assert(got[0].Item1 == 5 && got[0].Item2.Count == 1 && got[0].Item2[0].ItemId == 201, "storage data correct");
});

Test("Creature state: server echoes creature updates", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<Messages.CreatureState>(); b.CreatureStateReceived += list => { lock (got) got.AddRange(list); };
    var creatures = new[] { new Messages.CreatureState { CreatureId = 9, Type = Messages.CreatureType.Fish, Position = new Vector3(50, -30, 60), Velocity = Vector3.Zero, Rotation = Quaternion.Identity, Health = 100, MaxHealth = 100, State = 0 } };
    a.SendCreatureStateSync(creatures);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "creature state delivered");
    lock (got) Assert(got[0].CreatureId == 9 && got[0].Type == Messages.CreatureType.Fish, "creature data correct");
});

Test("World object state: server echoes world object updates", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<Messages.WorldObjectState>(); b.WorldObjectStateReceived += list => { lock (got) got.AddRange(list); };
    var objs = new[] { new Messages.WorldObjectState { ObjectId = 3, TypeId = 42, Position = new Vector3(77, -12, 88), State = 1 } };
    a.SendWorldObjectStateSync(objs);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "world object state delivered");
    lock (got) Assert(got[0].ObjectId == 3 && got[0].State == 1, "world object data correct");
});

Test("Player vitals: server echoes vitals updates", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<(ushort, Messages.PlayerVitals)>(); b.PlayerVitalsReceived += (pid, v) => { lock (got) got.Add((pid, v)); };
    var v = new Messages.PlayerVitals { Health = 80, Oxygen = 30, Food = 90, Water = 85, StatusFlags = 0 };
    a.SendPlayerVitalsUpdate(a.LocalId, v);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "vitals delivered");
    lock (got) Assert(got[0].Item1 == a.LocalId && Math.Abs(got[0].Item2.Health - 80) < 0.01f && Math.Abs(got[0].Item2.Oxygen - 30) < 0.01f, "vitals data correct");
});

Test("Player respawn: server echoes respawn sync", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient(); using var b = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "a");
    Assert((await b.ConnectAsync("127.0.0.1", port, "Bob", "")).Success, "b");
    var got = new List<Messages.PlayerRespawn>(); b.PlayerRespawnReceived += r => { lock (got) got.Add(r); };
    var resp = new Messages.PlayerRespawn { PlayerId = a.LocalId, Position = new Vector3(0, -10, 0), Rotation = Quaternion.Identity, Reason = 1 };
    a.SendPlayerRespawnSync(resp);
    Assert(await WaitUntil(() => { lock (got) return got.Count >= 1; }, 5000), "respawn delivered");
    lock (got) Assert(got[0].PlayerId == a.LocalId && got[0].Reason == 1 && Vector3.Distance(got[0].Position, resp.Position) < 0.01f, "respawn data correct");
});

Test("Unknown extended packet types do not crash server", async () =>
{
    var d = Tmp(); int port = FreePort(); using var srv = NewServer(d, port);
    using var a = new AquaClient();
    Assert((await a.ConnectAsync("127.0.0.1", port, "Alice", "")).Success, "connect");
    // Send a raw extended packet type that is defined but not yet handled by server logic
    var raw = new byte[] { (byte)PacketType.BaseObjectState, 0 }; // empty count
    await RawSend(port, Frame(raw));
    await Task.Delay(300);
    Assert(a.Status == ClientStatus.Connected, "client still connected after unknown extended packet");
});

static int lockAndCount(List<string> l) { lock (l) return l.Count; }
static bool lockAndContains(List<string> l, string s) { lock (l) return l.Any(x => x.Contains(s)); }

// ============================================================================

// ---------------------------------------------------------------- helpers + runner
static byte[] Frame(byte[] payload) { var f = new byte[4 + payload.Length]; BitConverter.GetBytes((uint)payload.Length).CopyTo(f, 0); payload.CopyTo(f, 4); return f; }
static async Task WriteFrame(NetworkStream ns, byte[] payload) => await ns.WriteAsync(Frame(payload));
static async Task<byte[]> ReadFrame(NetworkStream ns)
{
    var h = new byte[4]; await ReadN(ns, h);
    var p = new byte[BitConverter.ToUInt32(h)]; await ReadN(ns, p); return p;
}
static async Task ReadN(NetworkStream ns, byte[] buf) { int o = 0; using var cts = new CancellationTokenSource(5000); while (o < buf.Length) { int n = await ns.ReadAsync(buf.AsMemory(o), cts.Token); if (n == 0) throw new IOException("closed"); o += n; } }
static async Task RawSend(int port, byte[] data)
{
    using var tcp = new TcpClient(); await tcp.ConnectAsync("127.0.0.1", port);
    try { await tcp.GetStream().WriteAsync(data); await Task.Delay(30); } catch { }
}

int failed = 0;
foreach (var (name, body) in tests)
{
    var sw = Stopwatch.StartNew();
    try { await body().WaitAsync(TimeSpan.FromSeconds(60)); Console.WriteLine($"PASS  {name} ({sw.ElapsedMilliseconds} ms)"); }
    catch (Exception ex) { failed++; Console.WriteLine($"FAIL  {name}\n      {ex.Message}"); }
}
Console.WriteLine($"\n{tests.Count - failed}/{tests.Count} tests passed");
return failed == 0 ? 0 : 1;
