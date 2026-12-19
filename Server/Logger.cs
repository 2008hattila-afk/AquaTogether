using System.Text;

namespace AquaTogether.Server;

public enum LogLevel { Debug, Info, Warn, Error }

/// <summary>Console + daily log file. Thread-safe. Also writes local crash reports.</summary>
public sealed class Logger
{
    private readonly string _dir;
    private readonly object _lock = new();
    public LogLevel MinLevel { get; set; } = LogLevel.Info;
    public bool ConsoleOutput { get; set; } = true;

    public Logger(string logDir)
    {
        _dir = logDir;
        Directory.CreateDirectory(_dir);
    }

    public void Log(LogLevel level, string msg)
    {
        if (level < MinLevel) return;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level.ToString().ToUpperInvariant(),-5}] {msg}";
        lock (_lock)
        {
            if (ConsoleOutput) Console.WriteLine(line);
            try { File.AppendAllText(Path.Combine(_dir, $"server-{DateTime.Now:yyyyMMdd}.log"), line + Environment.NewLine, Encoding.UTF8); }
            catch { /* logging must never crash the server */ }
        }
    }

    public void Info(string m) => Log(LogLevel.Info, m);
    public void Warn(string m) => Log(LogLevel.Warn, m);
    public void Error(string m) => Log(LogLevel.Error, m);
    public void Debug(string m) => Log(LogLevel.Debug, m);

    public string WriteCrashReport(Exception ex, string context)
    {
        var path = Path.Combine(_dir, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        try
        {
            File.WriteAllText(path,
                $"AquaTogether crash report\nTime: {DateTime.Now:O}\nContext: {context}\nOS: {Environment.OSVersion}\n.NET: {Environment.Version}\n\n{ex}\n");
        }
        catch { }
        Error($"Crash report written: {path} ({context}: {ex.GetType().Name}: {ex.Message})");
        return path;
    }
}
