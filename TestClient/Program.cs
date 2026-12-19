using System.Numerics;
using AquaTogether.Client;
using AquaTogether.Shared;

// Standalone network test client (NO Subnautica involved). Simulates a swimming player.
// Usage: AquaTogether.TestClient <host> <port> <name> [password] [--idle]
if (args.Length < 3) { Console.WriteLine("Usage: AquaTogether.TestClient <host> <port> <name> [password] [--idle]"); return 2; }
var host = args[0]; var port = int.Parse(args[1]); var name = args[2];
var password = args.Length > 3 && args[3] != "--idle" ? args[3] : "";
bool idle = args.Contains("--idle");

var safeName = new string(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
var tokenFile = Path.Combine(AppContext.BaseDirectory, $"tokens_{safeName}.json");
using var client = new AquaClient(new FileTokenStore(tokenFile));
client.StatusChanged += s => Console.WriteLine($"[status] {s}");
client.PlayerJoined += p => Console.WriteLine($"[+] {p.Name} (id {p.Id})");
client.PlayerLeft += p => Console.WriteLine($"[-] {p.Name}");
client.ChatReceived += (n, t) => Console.WriteLine($"[chat] {n}: {t}");
client.StateCorrected += s => Console.WriteLine($"[server corrected position to {s.Position}]");
client.Disconnected += r => Console.WriteLine($"[disconnected] {r}");

var res = await client.ConnectAsync(host, port, name, password);
Console.WriteLine($"Connect: {(res.Success ? "OK" : "FAILED")} – {res.Message}");
if (!res.Success) return 1;
Console.WriteLine($"Server '{client.ServerName}', my id {client.LocalId}. Type text + Enter to chat, 'quit' to exit.");

var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
_ = Task.Run(async () =>
{
    float t = 0;
    Vector3 prev = Vector3.Zero;
    bool hasPrev = false;
    while (!cts.IsCancellationRequested)
    {
        t += 0.05f;
        var st = PlayerState.Default;
        st.Position = new Vector3(MathF.Cos(t) * 20, -10 + MathF.Sin(t * 0.5f) * 3, MathF.Sin(t) * 20); // ~20 m radius circle
        st.Velocity = hasPrev ? (st.Position - prev) / 0.05f : Vector3.Zero;
        prev = st.Position;
        hasPrev = true;
        st.Rotation = Quaternion.CreateFromYawPitchRoll(t + MathF.PI / 2, 0, 0);
        st.Flags = PlayerFlags.Swimming;
        if (!idle) client.SendState(st);
        try { await Task.Delay(50, cts.Token); } catch { }
    }
});
_ = Task.Run(async () =>
{
    while (!cts.IsCancellationRequested)
    {
        try { await Task.Delay(5000, cts.Token); } catch { }
        foreach (var p in client.Players.Values)
            Console.WriteLine($"  {p.Name,-16} pos=({p.State.Position.X,7:F1},{p.State.Position.Y,7:F1},{p.State.Position.Z,7:F1}) ping={client.RoundTripMs}ms t={client.WorldTime:F0}s");
    }
});
string? line;
while (!cts.IsCancellationRequested && (line = Console.ReadLine()) != null)
{
    if (line.Trim().Equals("quit", StringComparison.OrdinalIgnoreCase)) break;
    client.SendChat(line);
}
client.Disconnect();
await Task.Delay(300);
return 0;
