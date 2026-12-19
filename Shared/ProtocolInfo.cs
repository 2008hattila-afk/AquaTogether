namespace AquaTogether.Shared;

public static class ProtocolInfo
{
    public const int Version = 2;
    public const string AppVersion = "0.2.0";
    public const int DefaultPort = 11000;
    public const int MaxPacketSize = 16 * 1024;
    /// <summary>Max wire-frame size when encryption adds 28 bytes (12 nonce + 16 tag) per packet.</summary>
    public const int MaxEncryptedPacketSize = MaxPacketSize + 28;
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

    // ---- Gameplay extensions (IDs 128-255) ----
    VehicleState = 128,           // C→S / S→C: vehicle position, rotation, velocity, occupancy
    VehicleEnter = 129,           // C→S: player enters a vehicle
    VehicleLeave = 130,           // C→S: player leaves a vehicle
    BaseObjectPlace = 131,        // C→S: place a base building piece
    BaseObjectRemove = 132,       // C→S: remove a base building piece
    BaseObjectState = 133,        // S→C: base object state sync
    InventoryItem = 134,          // C→S / S→C: item pickup, drop, move, stack
    StorageContainerState = 135,  // S→C: storage container contents
    CreatureState = 136,          // S→C: creature position, state, health
    WorldObjectState = 137,       // S→C: world object (resource node, etc.) state
    PlayerVitals = 138,           // C→S / S→C: health, oxygen, food, water, status effects
    PlayerRespawn = 139,          // C→S / S→C: player death and respawn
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
