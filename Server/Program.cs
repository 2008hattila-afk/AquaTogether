using AquaTogether.Server;

// Usage: AquaTogether.Server [--config server.json] [--port N] [--password X] [--name "Server name"] [--max N] [--world name] [--no-console]
string configPath = "server.json";
string? port = null, password = null, name = null, max = null, world = null;
bool interactive = true;
for (int i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException("Missing value for " + args[i]);
    switch (args[i])
    {
        case "--config": configPath = Next(); break;
        case "--port": port = Next(); break;
        case "--password": password = Next(); break;
        case "--name": name = Next(); break;
        case "--max": max = Next(); break;
        case "--world": world = Next(); break;
        case "--no-console": interactive = false; break;
        case "--help": case "-h":
            Console.WriteLine("AquaTogether.Server [--config server.json] [--port N] [--password X] [--name NAME] [--max N] [--world NAME]");
            return 0;
        default: Console.Error.WriteLine("Unknown argument " + args[i]); return 2;
    }
}

password ??= Environment.GetEnvironmentVariable("AQUATOGETHER_PASSWORD");
var logDir = Path.Combine(Environment.CurrentDirectory, "logs");
var log = new Logger(logDir);
AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) log.WriteCrashReport(ex, "UnhandledException"); };
TaskScheduler.UnobservedTaskException += (_, e) => { log.WriteCrashReport(e.Exception, "UnobservedTaskException"); e.SetObserved(); };

ServerConfig cfg;
try
{
    cfg = ServerConfig.LoadOrCreate(configPath);
    if (port != null) cfg.Port = int.Parse(port);
    if (password != null) cfg.Password = password;
    if (name != null) cfg.ServerName = name;
    if (max != null) cfg.MaxPlayers = int.Parse(max);
    if (world != null) cfg.WorldName = world;
    cfg.Validate();
}
catch (Exception ex)
{
    log.Error("Invalid configuration: " + ex.Message);
    return 2;
}

var server = new GameServer(cfg, log);
try { server.Start(); }
catch (Exception ex) { log.WriteCrashReport(ex, "Start (is the port already in use?)"); return 1; }

var quit = new ManualResetEventSlim();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; quit.Set(); };
AppDomain.CurrentDomain.ProcessExit += (_, _) => quit.Set();

if (interactive)
{
    Console.WriteLine($"AquaTogether Server v{AquaTogether.Shared.ProtocolInfo.AppVersion} (Protocol v{AquaTogether.Shared.ProtocolInfo.Version})");
    Console.WriteLine("Commands: list | status | save | kick <name> | time | stop | help");
    _ = Task.Run(() =>
    {
        string? line;
        while ((line = Console.ReadLine()) != null)
        {
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            switch (parts[0].ToLowerInvariant())
            {
                case "list": Console.WriteLine($"{server.OnlineCount} online: {string.Join(", ", server.OnlineNames())}"); break;
                case "status": Console.WriteLine($"v{AquaTogether.Shared.ProtocolInfo.AppVersion} | protocol v{AquaTogether.Shared.ProtocolInfo.Version} | port {server.Port} | online {server.OnlineCount}/{cfg.MaxPlayers} | uptime {server.Uptime:hh\\:mm\\:ss} | time {server.WorldTime:F0}s"); break;
                case "save": server.Save(); break;
                case "time": Console.WriteLine($"World time {server.WorldTime:F0}s"); break;
                case "kick": Console.WriteLine(parts.Length > 1 && server.Kick(parts[1]) ? "Kicked." : "No such online player."); break;
                case "stop": case "quit": case "exit": quit.Set(); return;
                default: Console.WriteLine("Commands: list | status | save | kick <name> | time | stop"); break;
            }
        }
        // stdin closed (e.g. launcher gone): keep running if --no-console was not requested
    });
}
quit.Wait();
server.Stop();
return 0;
