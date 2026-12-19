namespace AquaTogether.Shared;

public static class ProtocolInfo
{
    public const int Version = 2;
    public const string AppVersion = "0.2.0";
    public const int DefaultPort = 11000;
    public const int MaxPacketSize = 16 * 1024;
    public const int MinNameLength = 2;
    public const int MaxNameLength = 24;
    public const int MaxVersionLength = 32;
    public const int MaxChatLength = 200;
    public const int MaxPlayersLimit = 8;
    public const int NonceSize = 16;
    public const int TokenSize = 16;
    public const int ProofSize = 32;
}

/// <summary>Capability bitmask exchanged during handshake so future extensions can be negotiated cleanly.</summary>
[Flags]
public enum ProtocolCapabilities : uint
{
    None = 0,
    Velocity = 1 << 0,
    GamePlugin = 1 << 1,
    SavedStateOnResume = 1 << 2,
    PlayerListSync = 1 << 3,
    DefaultServer = Velocity | SavedStateOnResume | PlayerListSync,
    DefaultClient = Velocity | SavedStateOnResume | PlayerListSync,
}

/// <summary>
/// Packet IDs 1..127 are reserved for core protocol messages.
/// IDs 128..255 are reserved for future Subnautica gameplay extensions (inventory, base building, vehicles, creatures, resources).
/// </summary>
public enum PacketType : byte
{
    ServerChallenge = 1,
    ClientHello = 2,
    ServerWelcome = 3,
    ServerReject = 4,
    PlayerState = 5,
    WorldSnapshot = 6,
    PlayerJoined = 7,
    PlayerLeft = 8,
    Chat = 9,
    Ping = 10,
    Pong = 11,
    Disconnect = 12,
    StateCorrection = 13,
    PlayerListRequest = 14,
    PlayerListResponse = 15,
}

public enum RejectReason : byte
{
    Unknown = 0,
    ProtocolMismatch = 1,
    WrongPassword = 2,
    ServerFull = 3,
    InvalidName = 4,
    NameInUse = 5,
    NameReserved = 6,
    TooManyAttempts = 7,
}

public class ProtocolException : Exception
{
    public ProtocolException(string message) : base(message) { }
}
