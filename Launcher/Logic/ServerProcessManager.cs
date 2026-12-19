using System.Diagnostics;
using System.IO;

namespace AquaTogether.Launcher.Logic;

/// <summary>Starts/stops the dedicated server as a child process and relays its console output.</summary>
public sealed class ServerProcessManager : IDisposable
{
    private Process? _proc;
    public event Action<string>? OutputLine;
    public bool IsRunning => _proc is { HasExited: false };
    public int? RunningPort { get; private set; }
    public int? ProcessId => IsRunning ? _proc?.Id : null;

    /// <summary>Looks for the server next to the launcher: ..\Server\ or .\Server\ (exe first, then dll via 'dotnet').</summary>
    public static (string FileName, string Prefix, string WorkDirOfBinary)? LocateServer(out string searched)
    {
        var bases = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Server"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Server")),
        };
        searched = string.Join("; ", bases);
        foreach (var b in bases)
        {
            var exe = Path.Combine(b, "AquaTogether.Server.exe");
            if (File.Exists(exe)) return (exe, "", b);
            var dll = Path.Combine(b, "AquaTogether.Server.dll");
            if (File.Exists(dll)) return ("dotnet", $"\"{dll}\" ", b);
        }
        return null;
    }

    public void Start(string serverName, string world, string password, int maxPlayers, int port)
    {
        if (IsRunning) throw new InvalidOperationException("Server already running");
        var loc = LocateServer(out var searched) ?? throw new FileNotFoundException(searched);
        Directory.CreateDirectory(LauncherSettings.ServerDir);

        string Q(string s) => "\"" + s.Replace("\"", "\\\"") + "\"";
        var args = loc.Prefix + $"--config {Q(Path.Combine(LauncherSettings.ServerDir, "server.json"))} --port {port} --max {maxPlayers} --name {Q(serverName)} --world {Q(world)}";
        // Password goes through an environment variable so it does not show up in the process list.

        var psi = new ProcessStartInfo(loc.FileName, args)
        {
            WorkingDirectory = LauncherSettings.ServerDir,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        if (!string.IsNullOrEmpty(password)) psi.Environment["AQUATOGETHER_PASSWORD"] = password;
        var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => { if (e.Data != null) OutputLine?.Invoke(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) OutputLine?.Invoke("[stderr] " + e.Data); };
        p.Exited += (_, _) => { RunningPort = null; OutputLine?.Invoke("[server process exited]"); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        _proc = p;
        RunningPort = port;
        LauncherLog.Write("INFO", $"Server started (PID {p.Id}): {loc.FileName} {args} (password {(string.IsNullOrEmpty(password) ? "off" : "set")})");
    }

    public void SendCommand(string cmd)
    {
        try { if (IsRunning) { _proc!.StandardInput.WriteLine(cmd); _proc.StandardInput.Flush(); } } catch { }
    }

    public void Stop()
    {
        var p = _proc;
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                SendCommand("stop");
                if (!p.WaitForExit(8000)) { LauncherLog.Write("WARN", "Server did not stop in 8s, killing"); p.Kill(true); }
            }
        }
        catch (Exception ex) { LauncherLog.Write("WARN", "Stop error: " + ex.Message); }
        _proc = null;
        RunningPort = null;
    }

    public void Dispose() => Stop();
}
