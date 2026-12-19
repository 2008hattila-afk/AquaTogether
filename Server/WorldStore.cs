using System.Numerics;
using System.Text.Json;
using AquaTogether.Shared;

namespace AquaTogether.Server;

public sealed class SavedPlayer
{
    public string Name { get; set; } = "";
    public string TokenHash { get; set; } = "";   // base64(SHA256(token))
    public float[] Position { get; set; } = new float[3];
    public float[] Velocity { get; set; } = new float[3];
    public float[] Rotation { get; set; } = { 0, 0, 0, 1 };
    public float Health { get; set; } = 100;
    public float Oxygen { get; set; } = 45;
    public float Food { get; set; } = 100;
    public float Water { get; set; } = 100;
    public byte Flags { get; set; }
    public bool HasBaseline { get; set; }
    public DateTime LastSeenUtc { get; set; }
}

public sealed class SavedWorld
{
    public int FormatVersion { get; set; } = 2;
    public string WorldName { get; set; } = "";
    public float WorldTime { get; set; }
    public DateTime SavedUtc { get; set; }
    public List<SavedPlayer> Players { get; set; } = new();
}

/// <summary>JSON world persistence: atomic write + rotating backups + fallback to the newest valid backup on corruption.</summary>
public sealed class WorldStore
{
    private readonly string _worldDir, _backupDir, _file;
    private readonly int _keep;
    private readonly Logger _log;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public WorldStore(string dataDir, string worldName, int backupsToKeep, Logger log)
    {
        _worldDir = Path.Combine(dataDir, "worlds", worldName);
        _backupDir = Path.Combine(_worldDir, "backups");
        _file = Path.Combine(_worldDir, "world.json");
        _keep = Math.Max(1, backupsToKeep);
        _log = log;
        Directory.CreateDirectory(_backupDir);
    }

    public string FilePath => _file;
    public string BackupDirectory => _backupDir;

    public SavedWorld? Load()
    {
        if (File.Exists(_file))
        {
            var w = TryRead(_file);
            if (w != null) return w;
            _log.Error("world.json is corrupted – trying backups");
            var quarantine = _file + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try { File.Move(_file, quarantine); } catch { }
        }
        foreach (var b in Directory.GetFiles(_backupDir, "world_*.json").OrderByDescending(f => f))
        {
            var w = TryRead(b);
            if (w != null) { _log.Warn("Recovered world from backup " + Path.GetFileName(b)); return w; }
        }
        return null;
    }

    private SavedWorld? TryRead(string path)
    {
        try
        {
            var w = JsonSerializer.Deserialize<SavedWorld>(File.ReadAllText(path));
            if (w == null || w.FormatVersion is not (1 or 2)) return null;
            foreach (var p in w.Players)
            {
                if (p.Position == null || p.Position.Length != 3 || p.Rotation == null || p.Rotation.Length != 4) return null;
                if (p.Velocity == null || p.Velocity.Length != 3) p.Velocity = new float[3];
            }
            return w;
        }
        catch (Exception ex) { _log.Warn($"Cannot read {Path.GetFileName(path)}: {ex.Message}"); return null; }
    }

    public void Save(SavedWorld world)
    {
        world.FormatVersion = 2;
        world.SavedUtc = DateTime.UtcNow;
        Directory.CreateDirectory(_worldDir);
        if (File.Exists(_file))
        {
            var bk = Path.Combine(_backupDir, $"world_{DateTime.Now:yyyyMMdd_HHmmss_fff}.json");
            File.Copy(_file, bk, overwrite: true);
            foreach (var old in Directory.GetFiles(_backupDir, "world_*.json").OrderByDescending(f => f).Skip(_keep))
                try { File.Delete(old); } catch { }
        }
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(world, Json));
        File.Move(tmp, _file, overwrite: true);
    }

    public static PlayerState ToState(SavedPlayer p) => new()
    {
        Position = new Vector3(p.Position[0], p.Position[1], p.Position[2]),
        Velocity = p.Velocity is { Length: 3 } ? new Vector3(p.Velocity[0], p.Velocity[1], p.Velocity[2]) : Vector3.Zero,
        Rotation = new Quaternion(p.Rotation[0], p.Rotation[1], p.Rotation[2], p.Rotation[3]),
        Health = p.Health, Oxygen = p.Oxygen, Food = p.Food, Water = p.Water, Flags = (PlayerFlags)p.Flags,
    };
}
