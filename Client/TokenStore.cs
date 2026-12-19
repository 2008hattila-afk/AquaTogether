using System.Text.Json;

namespace AquaTogether.Client;

public interface ITokenStore
{
    byte[]? Get(string host, int port, string name);
    void Set(string host, int port, string name, byte[] token);
}

public sealed class MemoryTokenStore : ITokenStore
{
    private readonly Dictionary<string, byte[]> _d = new();
    public byte[]? Get(string host, int port, string name) { lock (_d) return _d.TryGetValue(Key(host, port, name), out var t) ? t : null; }
    public void Set(string host, int port, string name, byte[] token) { lock (_d) _d[Key(host, port, name)] = token; }
    internal static string Key(string h, int p, string n) => $"{h.ToLowerInvariant()}:{p}:{n.ToLowerInvariant()}";
}

/// <summary>Remembers the reconnect token per server+player name, so the same player gets their slot and state back.</summary>
public sealed class FileTokenStore : ITokenStore
{
    private readonly string _path;
    private readonly object _lock = new();
    public FileTokenStore(string path) { _path = path; }

    private Dictionary<string, string> Read()
    {
        try { return File.Exists(_path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path)) ?? new() : new(); }
        catch { return new(); }
    }

    public byte[]? Get(string host, int port, string name)
    {
        lock (_lock)
        {
            if (!Read().TryGetValue(MemoryTokenStore.Key(host, port, name), out var b64)) return null;
            try { return Convert.FromBase64String(b64); } catch { return null; }
        }
    }

    public void Set(string host, int port, string name, byte[] token)
    {
        lock (_lock)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(_path))!;
            Directory.CreateDirectory(dir);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    var d = Read();
                    d[MemoryTokenStore.Key(host, port, name)] = Convert.ToBase64String(token);
                    var tmp = $"{_path}.{Guid.NewGuid():N}.tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(d));
                    File.Move(tmp, _path, overwrite: true);
                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(25 * (attempt + 1));
                }
                catch
                {
                    return;
                }
            }
        }
    }
}
