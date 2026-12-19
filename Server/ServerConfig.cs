using System.Text.Json;
using AquaTogether.Shared;

namespace AquaTogether.Server;

public sealed class ServerConfig
{
    public string ServerName { get; set; } = "AquaTogether Server";
    public int Port { get; set; } = ProtocolInfo.DefaultPort;
    /// <summary>Empty = no password.</summary>
    public string Password { get; set; } = "";
    /// <summary>Optional admin password for server commands (kick, ban, save, stop, etc.). Empty = admin disabled.</summary>
    public string AdminPassword { get; set; } = "";
    public int MaxPlayers { get; set; } = 4;
    public string WorldName { get; set; } = "world1";
    public string DataDirectory { get; set; } = "data";
    public int TickRateHz { get; set; } = 20;
    public int AutosaveMinutes { get; set; } = 5;
    public int BackupsToKeep { get; set; } = 10;
    /// <summary>Anti-cheat plausibility limit in metres/second (fastest legit travel incl. vehicles is far below this).</summary>
    public float MaxSpeedMetersPerSecond { get; set; } = 60f;
    public float DayLengthSeconds { get; set; } = 1200f;
    /// <summary>Seconds a disconnected player slot is held for reconnect.</summary>
    public int ReconnectGraceSeconds { get; set; } = 120;
    public int IdleTimeoutSeconds { get; set; } = 15;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, ReadCommentHandling = JsonCommentHandling.Skip };

    public void Validate()
    {
        if (Port is < 1 or > 65535) throw new InvalidDataException("Port must be 1-65535");
        if (MaxPlayers is < 1 or > ProtocolInfo.MaxPlayersLimit) throw new InvalidDataException($"MaxPlayers must be 1-{ProtocolInfo.MaxPlayersLimit}");
        if (TickRateHz is < 1 or > 60) throw new InvalidDataException("TickRateHz must be 1-60");
        if (string.IsNullOrWhiteSpace(WorldName) || WorldName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new InvalidDataException("WorldName contains invalid characters");
        if (MaxSpeedMetersPerSecond <= 0 || DayLengthSeconds <= 0) throw new InvalidDataException("Speed/day length must be positive");
        if (ServerName.Length is < 1 or > 64) throw new InvalidDataException("ServerName must be 1-64 characters");
        if (AdminPassword.Length > 64) throw new InvalidDataException("AdminPassword must be at most 64 characters");
    }

    public static ServerConfig LoadOrCreate(string path)
    {
        if (!File.Exists(path))
        {
            var c = new ServerConfig();
            File.WriteAllText(path, JsonSerializer.Serialize(c, Json));
            return c;
        }
        var cfg = JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Empty config");
        cfg.Validate();
        return cfg;
    }

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
}
