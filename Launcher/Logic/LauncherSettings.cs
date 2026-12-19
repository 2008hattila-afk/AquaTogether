using System.IO;
using System.Text.Json;
using AquaTogether.GameIntegration;

namespace AquaTogether.Launcher.Logic;

public sealed class FavoriteServer
{
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 11000;
    public override string ToString() => $"{Name}  –  {Host}:{Port}";
}

public sealed class LauncherSettings
{
    public string Language { get; set; } = "hu";
    public string GameDirectory { get; set; } = "";
    public int DefaultPort { get; set; } = 11000;
    public int LastPort { get; set; } = 11000;
    public bool AutoReconnect { get; set; } = true;
    public bool Animations { get; set; } = true;
    public string PlayerName { get; set; } = "";
    public string LastHost { get; set; } = "";
    public string ServerName { get; set; } = "AquaTogether Server";
    public string WorldName { get; set; } = "world1";
    public int MaxPlayers { get; set; } = 4;
    public List<FavoriteServer> Favorites { get; set; } = new();

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AquaTogether");
    public static string FilePath => Path.Combine(DataDir, "launcher.json");
    public static string LogDir => Path.Combine(DataDir, "logs");
    public static string ServerDir => Path.Combine(DataDir, "server");

    public UiLanguage UiLang => Language == "en" ? UiLanguage.English : UiLanguage.Hungarian;

    public static LauncherSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath)) ?? new LauncherSettings();
        }
        catch (Exception ex) { LauncherLog.Write("WARN", "Settings unreadable, using defaults: " + ex.Message); }
        return new LauncherSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(DataDir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FilePath, overwrite: true);
    }
}

public static class LauncherLog
{
    private static readonly object L = new();

    public static string CurrentFile => Path.Combine(LauncherSettings.LogDir, $"launcher-{DateTime.Now:yyyyMMdd}.log");

    public static void Write(string level, string msg)
    {
        try
        {
            lock (L)
            {
                Directory.CreateDirectory(LauncherSettings.LogDir);
                File.AppendAllText(CurrentFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level,-5}] {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }

    public static string WriteCrash(Exception ex, string context)
    {
        var path = Path.Combine(LauncherSettings.LogDir, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        try
        {
            Directory.CreateDirectory(LauncherSettings.LogDir);
            File.WriteAllText(path, $"AquaTogether launcher crash report\nTime: {DateTime.Now:O}\nContext: {context}\nOS: {Environment.OSVersion}\n.NET: {Environment.Version}\n\n{ex}\n");
        }
        catch { }
        return path;
    }

    public static string Tail(int lines)
    {
        try
        {
            if (!File.Exists(CurrentFile)) return "";
            var all = File.ReadAllLines(CurrentFile);
            return string.Join(Environment.NewLine, all.Skip(Math.Max(0, all.Length - lines)));
        }
        catch (Exception ex) { return ex.Message; }
    }
}
