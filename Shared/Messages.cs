using System.Numerics;

namespace AquaTogether.Shared;

[Flags]
public enum PlayerFlags : byte
{
    None = 0,
    Swimming = 1,
    Dead = 2,
    InVehicle = 4,
    InBase = 8,
    UsingTool = 16,
}

/// <summary>Per-player state replicated between clients. Server validates it; clients never get to dictate it blindly.</summary>
public struct PlayerState
{
    public const byte ValidFlagsMask = 0x1F;

    public Vector3 Position;
    public Vector3 Velocity;
    public Quaternion Rotation;
    public float Health;
    public float Oxygen;
    public float Food;
    public float Water;
    public PlayerFlags Flags;

    public static PlayerState Default => new()
    {
        Rotation = Quaternion.Identity, Health = 100, Oxygen = 45, Food = 100, Water = 100,
    };

    public void Write(PacketWriter w)
    {
        w.WriteVector3(Position); w.WriteVector3(Velocity); w.WriteQuaternion(Rotation);
        w.WriteSingle(Health); w.WriteSingle(Oxygen); w.WriteSingle(Food); w.WriteSingle(Water);
        w.WriteByte((byte)Flags);
    }

    public static PlayerState Read(PacketReader r)
    {
        var s = new PlayerState
        {
            Position = r.ReadVector3(), Velocity = r.ReadVector3(), Rotation = r.ReadQuaternion(),
            Health = r.ReadSingle(), Oxygen = r.ReadSingle(), Food = r.ReadSingle(), Water = r.ReadSingle(),
        };
        var f = r.ReadByte();
        if ((f & ~ValidFlagsMask) != 0) throw new ProtocolException($"Unknown player flags: 0x{f:X2}");
        s.Flags = (PlayerFlags)f;
        return s;
    }
}

public record PlayerInfo(ushort Id, string Name, PlayerState State);

public static class Messages
{
    // ---- Handshake (Protocol v2) -----------------------------------------
    public static byte[] ServerChallenge(int protocol, byte[] nonce, bool passwordRequired, string serverName,
        ProtocolCapabilities capabilities = ProtocolCapabilities.DefaultServer, string serverVersion = ProtocolInfo.AppVersion)
    {
        var w = new PacketWriter(PacketType.ServerChallenge, 96);
        w.WriteInt32(protocol); w.WriteBytes(nonce); w.WriteBool(passwordRequired); w.WriteString(serverName);
        w.WriteUInt32((uint)capabilities); w.WriteString(serverVersion);
        return w.ToArray();
    }
    public static (int Protocol, byte[] Nonce, bool PasswordRequired, string ServerName, ProtocolCapabilities Capabilities, string ServerVersion) ReadServerChallenge(PacketReader r)
        => (r.ReadInt32(), r.ReadBytes(ProtocolInfo.NonceSize), r.ReadBool(), r.ReadString(128),
            (ProtocolCapabilities)r.ReadUInt32(), r.ReadString(ProtocolInfo.MaxVersionLength * 2));

    public static byte[] ClientHello(int protocol, string name, byte[] proof, byte[] token,
        ProtocolCapabilities capabilities = ProtocolCapabilities.DefaultClient, string clientVersion = ProtocolInfo.AppVersion)
    {
        var w = new PacketWriter(PacketType.ClientHello, 128);
        w.WriteInt32(protocol); w.WriteString(name); w.WriteBytes(proof); w.WriteBytes(token);
        w.WriteUInt32((uint)capabilities); w.WriteString(clientVersion);
        return w.ToArray();
    }
    public static (int Protocol, string Name, byte[] Proof, byte[] Token, ProtocolCapabilities Capabilities, string ClientVersion) ReadClientHello(PacketReader r)
        => (r.ReadInt32(), r.ReadString(ProtocolInfo.MaxNameLength * 4), r.ReadBytes(ProtocolInfo.ProofSize), r.ReadBytes(ProtocolInfo.TokenSize),
            (ProtocolCapabilities)r.ReadUInt32(), r.ReadString(ProtocolInfo.MaxVersionLength * 2));

    public static byte[] ServerWelcome(ushort id, byte[] token, string serverName, float worldTime, int maxPlayers,
        bool resumed, bool hasSavedState, PlayerState savedState, IReadOnlyList<PlayerInfo> others)
    {
        var w = new PacketWriter(PacketType.ServerWelcome, 256);
        w.WriteUInt16(id); w.WriteBytes(token); w.WriteString(serverName); w.WriteSingle(worldTime);
        w.WriteByte((byte)maxPlayers); w.WriteBool(resumed);
        w.WriteBool(hasSavedState);
        if (hasSavedState) savedState.Write(w);
        w.WriteByte((byte)others.Count);
        foreach (var p in others) { w.WriteUInt16(p.Id); w.WriteString(p.Name); p.State.Write(w); }
        return w.ToArray();
    }
    public static (ushort Id, byte[] Token, string ServerName, float WorldTime, int MaxPlayers, bool Resumed, bool HasSavedState, PlayerState SavedState, List<PlayerInfo> Others) ReadServerWelcome(PacketReader r)
    {
        var id = r.ReadUInt16(); var token = r.ReadBytes(ProtocolInfo.TokenSize); var sn = r.ReadString(128);
        var wt = r.ReadSingle(); int max = r.ReadByte(); var resumed = r.ReadBool();
        var hasSaved = r.ReadBool();
        var saved = hasSaved ? PlayerState.Read(r) : PlayerState.Default;
        int n = r.ReadByte();
        if (n > ProtocolInfo.MaxPlayersLimit) throw new ProtocolException("Too many players in welcome");
        var list = new List<PlayerInfo>(n);
        for (int i = 0; i < n; i++) list.Add(new PlayerInfo(r.ReadUInt16(), r.ReadString(ProtocolInfo.MaxNameLength * 4), PlayerState.Read(r)));
        return (id, token, sn, wt, max, resumed, hasSaved, saved, list);
    }

    public static byte[] ServerReject(RejectReason reason, string message)
    {
        var w = new PacketWriter(PacketType.ServerReject);
        w.WriteByte((byte)reason); w.WriteString(message);
        return w.ToArray();
    }
    public static (RejectReason Reason, string Message) ReadServerReject(PacketReader r)
        => ((RejectReason)r.ReadByte(), r.ReadString(512));

    // ---- Gameplay --------------------------------------------------------
    public static byte[] PlayerStateUpdate(uint sequence, PlayerState s)
    {
        var w = new PacketWriter(PacketType.PlayerState, 64);
        w.WriteUInt32(sequence); s.Write(w);
        return w.ToArray();
    }
    public static (uint Sequence, PlayerState State) ReadPlayerStateUpdate(PacketReader r)
        => (r.ReadUInt32(), PlayerState.Read(r));

    public static byte[] StateCorrection(uint ackSequence, PlayerState s)
    {
        var w = new PacketWriter(PacketType.StateCorrection, 64);
        w.WriteUInt32(ackSequence); s.Write(w);
        return w.ToArray();
    }
    public static (uint Sequence, PlayerState State) ReadStateCorrection(PacketReader r)
        => (r.ReadUInt32(), PlayerState.Read(r));

    public static byte[] WorldSnapshot(uint tick, float worldTime, IReadOnlyList<(ushort Id, PlayerState State)> players)
    {
        var w = new PacketWriter(PacketType.WorldSnapshot, 16 + players.Count * 48);
        w.WriteUInt32(tick); w.WriteSingle(worldTime); w.WriteByte((byte)players.Count);
        foreach (var (id, st) in players) { w.WriteUInt16(id); st.Write(w); }
        return w.ToArray();
    }
    public static (uint Tick, float WorldTime, List<(ushort Id, PlayerState State)> Players) ReadWorldSnapshot(PacketReader r)
    {
        var tick = r.ReadUInt32(); var wt = r.ReadSingle(); int n = r.ReadByte();
        if (n > ProtocolInfo.MaxPlayersLimit) throw new ProtocolException("Too many players in snapshot");
        var l = new List<(ushort, PlayerState)>(n);
        for (int i = 0; i < n; i++) l.Add((r.ReadUInt16(), PlayerState.Read(r)));
        return (tick, wt, l);
    }

    public static byte[] PlayerJoined(ushort id, string name, PlayerState s)
    {
        var w = new PacketWriter(PacketType.PlayerJoined, 96);
        w.WriteUInt16(id); w.WriteString(name); s.Write(w);
        return w.ToArray();
    }
    public static PlayerInfo ReadPlayerJoined(PacketReader r)
        => new(r.ReadUInt16(), r.ReadString(ProtocolInfo.MaxNameLength * 4), PlayerState.Read(r));

    public static byte[] PlayerLeft(ushort id)
    {
        var w = new PacketWriter(PacketType.PlayerLeft);
        w.WriteUInt16(id);
        return w.ToArray();
    }
    public static ushort ReadPlayerLeft(PacketReader r) => r.ReadUInt16();

    /// <summary>Client -> server: only text. Server -> client: sender id + text.</summary>
    public static byte[] ChatToServer(string text)
    {
        var w = new PacketWriter(PacketType.Chat);
        w.WriteUInt16(0); w.WriteString(text);
        return w.ToArray();
    }
    public static byte[] ChatFromServer(ushort senderId, string text)
    {
        var w = new PacketWriter(PacketType.Chat);
        w.WriteUInt16(senderId); w.WriteString(text);
        return w.ToArray();
    }
    public static (ushort SenderId, string Text) ReadChat(PacketReader r)
        => (r.ReadUInt16(), r.ReadString(ProtocolInfo.MaxChatLength * 4));

    public static byte[] Ping(PacketType type, long stamp)
    {
        var w = new PacketWriter(type);
        w.WriteInt64(stamp);
        return w.ToArray();
    }
    public static long ReadPing(PacketReader r) => r.ReadInt64();

    public static byte[] Disconnect(string reason)
    {
        var w = new PacketWriter(PacketType.Disconnect);
        w.WriteString(reason);
        return w.ToArray();
    }
    public static string ReadDisconnect(PacketReader r) => r.ReadString(512);

    public static byte[] PlayerListRequest() => new PacketWriter(PacketType.PlayerListRequest, 8).ToArray();

    public static byte[] PlayerListResponse(IReadOnlyList<PlayerInfo> players)
    {
        var w = new PacketWriter(PacketType.PlayerListResponse, 16 + players.Count * 72);
        w.WriteByte((byte)players.Count);
        foreach (var p in players) { w.WriteUInt16(p.Id); w.WriteString(p.Name); p.State.Write(w); }
        return w.ToArray();
    }
    public static List<PlayerInfo> ReadPlayerListResponse(PacketReader r)
    {
        int n = r.ReadByte();
        if (n > ProtocolInfo.MaxPlayersLimit) throw new ProtocolException("Too many players in player list");
        var list = new List<PlayerInfo>(n);
        for (int i = 0; i < n; i++) list.Add(new PlayerInfo(r.ReadUInt16(), r.ReadString(ProtocolInfo.MaxNameLength * 4), PlayerState.Read(r)));
        return list;
    }

    // ========================================================================
    // Gameplay extensions (PacketType 128-255)
    // ========================================================================

    public enum VehicleType : byte { None = 0, Seamoth = 1, Cyclops = 2, PrawnSuit = 3 }

    public struct VehicleState
    {
        public ushort VehicleId;
        public VehicleType Type;
        public Vector3 Position;
        public Vector3 Velocity;
        public Quaternion Rotation;
        public ushort OccupantId; // 0 = unoccupied
        public float Health;
        public float MaxHealth;

        public static VehicleState Default => new() { Rotation = Quaternion.Identity, Health = 100, MaxHealth = 1000 };

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(VehicleId); w.WriteByte((byte)Type);
            w.WriteVector3(Position); w.WriteVector3(Velocity); w.WriteQuaternion(Rotation);
            w.WriteUInt16(OccupantId); w.WriteSingle(Health); w.WriteSingle(MaxHealth);
        }

        public static VehicleState Read(PacketReader r)
        {
            return new VehicleState
            {
                VehicleId = r.ReadUInt16(),
                Type = (VehicleType)r.ReadByte(),
                Position = r.ReadVector3(),
                Velocity = r.ReadVector3(),
                Rotation = r.ReadQuaternion(),
                OccupantId = r.ReadUInt16(),
                Health = r.ReadSingle(),
                MaxHealth = r.ReadSingle(),
            };
        }
    }

    public static byte[] VehicleStateUpdatePacked(VehicleState s)
    {
        var w = new PacketWriter(PacketType.VehicleState, 64);
        s.Write(w);
        return w.ToArray();
    }
    public static VehicleState ReadVehicleState(PacketReader r) => VehicleState.Read(r);

    public static byte[] VehicleEnter(ushort playerId, ushort vehicleId)
    {
        var w = new PacketWriter(PacketType.VehicleEnter, 8);
        w.WriteUInt16(playerId); w.WriteUInt16(vehicleId);
        return w.ToArray();
    }
    public static (ushort PlayerId, ushort VehicleId) ReadVehicleEnter(PacketReader r) => (r.ReadUInt16(), r.ReadUInt16());

    public static byte[] VehicleLeave(ushort playerId, ushort vehicleId)
    {
        var w = new PacketWriter(PacketType.VehicleLeave, 8);
        w.WriteUInt16(playerId); w.WriteUInt16(vehicleId);
        return w.ToArray();
    }
    public static (ushort PlayerId, ushort VehicleId) ReadVehicleLeave(PacketReader r) => (r.ReadUInt16(), r.ReadUInt16());

    public enum BaseObjectType : byte { None = 0, Foundation = 1, Wall = 2, Window = 3, Door = 4, Hatch = 5, MultipurposeRoom = 6, Growbed = 7, SolarPanel = 8, Bioreactor = 9, Fabricator = 10, Storage = 11 }

    public struct BaseObjectState
    {
        public ushort ObjectId;
        public BaseObjectType Type;
        public Vector3 Position;
        public Quaternion Rotation;
        public float Health;
        public float MaxHealth;
        public bool Powered;
        public ushort ConnectedTo; // 0 = none

        public static BaseObjectState Default => new() { Rotation = Quaternion.Identity, Health = 100, MaxHealth = 1000 };

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(ObjectId); w.WriteByte((byte)Type);
            w.WriteVector3(Position); w.WriteQuaternion(Rotation);
            w.WriteSingle(Health); w.WriteSingle(MaxHealth); w.WriteBool(Powered);
            w.WriteUInt16(ConnectedTo);
        }

        public static BaseObjectState Read(PacketReader r)
        {
            return new BaseObjectState
            {
                ObjectId = r.ReadUInt16(),
                Type = (BaseObjectType)r.ReadByte(),
                Position = r.ReadVector3(),
                Rotation = r.ReadQuaternion(),
                Health = r.ReadSingle(),
                MaxHealth = r.ReadSingle(),
                Powered = r.ReadBool(),
                ConnectedTo = r.ReadUInt16(),
            };
        }
    }

    public static byte[] BaseObjectPlace(BaseObjectState s)
    {
        var w = new PacketWriter(PacketType.BaseObjectPlace, 64);
        s.Write(w);
        return w.ToArray();
    }
    public static BaseObjectState ReadBaseObjectPlace(PacketReader r) => BaseObjectState.Read(r);

    public static byte[] BaseObjectRemove(ushort objectId)
    {
        var w = new PacketWriter(PacketType.BaseObjectRemove, 4);
        w.WriteUInt16(objectId);
        return w.ToArray();
    }
    public static ushort ReadBaseObjectRemove(PacketReader r) => r.ReadUInt16();

    public static byte[] BaseObjectStateSync(IReadOnlyList<BaseObjectState> objects)
    {
        var w = new PacketWriter(PacketType.BaseObjectState, 16 + objects.Count * 60);
        w.WriteByte((byte)objects.Count);
        foreach (var o in objects) o.Write(w);
        return w.ToArray();
    }
    public static List<BaseObjectState> ReadBaseObjectState(PacketReader r)
    {
        int n = r.ReadByte();
        var list = new List<BaseObjectState>(n);
        for (int i = 0; i < n; i++) list.Add(BaseObjectState.Read(r));
        return list;
    }

    public struct InventoryItem
    {
        public ushort ItemId;
        public byte Slot;
        public ushort Count;
        public byte StackSize;

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(ItemId); w.WriteByte(Slot); w.WriteUInt16(Count); w.WriteByte(StackSize);
        }

        public static InventoryItem Read(PacketReader r)
        {
            return new InventoryItem { ItemId = r.ReadUInt16(), Slot = r.ReadByte(), Count = r.ReadUInt16(), StackSize = r.ReadByte() };
        }
    }

    public static byte[] InventoryItemUpdate(IReadOnlyList<InventoryItem> items)
    {
        var w = new PacketWriter(PacketType.InventoryItem, 16 + items.Count * 10);
        w.WriteByte((byte)items.Count);
        foreach (var it in items) it.Write(w);
        return w.ToArray();
    }
    public static List<InventoryItem> ReadInventoryItemUpdate(PacketReader r)
    {
        int n = r.ReadByte();
        var list = new List<InventoryItem>(n);
        for (int i = 0; i < n; i++) list.Add(InventoryItem.Read(r));
        return list;
    }

    public static byte[] StorageContainerState(ushort containerId, IReadOnlyList<InventoryItem> items)
    {
        var w = new PacketWriter(PacketType.StorageContainerState, 16 + items.Count * 10);
        w.WriteUInt16(containerId); w.WriteByte((byte)items.Count);
        foreach (var it in items) it.Write(w);
        return w.ToArray();
    }
    public static (ushort ContainerId, List<InventoryItem> Items) ReadStorageContainerState(PacketReader r)
    {
        var cid = r.ReadUInt16();
        int n = r.ReadByte();
        var list = new List<InventoryItem>(n);
        for (int i = 0; i < n; i++) list.Add(InventoryItem.Read(r));
        return (cid, list);
    }

    public enum CreatureType : byte { None = 0, Fish = 1, Predator = 2, Leviathan = 3, Other = 4 }

    public struct CreatureState
    {
        public ushort CreatureId;
        public CreatureType Type;
        public Vector3 Position;
        public Vector3 Velocity;
        public Quaternion Rotation;
        public float Health;
        public float MaxHealth;
        public byte State; // 0=idle, 1=aggressive, 2=fleeing, 3=dead

        public static CreatureState Default => new() { Rotation = Quaternion.Identity, Health = 100, MaxHealth = 1000 };

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(CreatureId); w.WriteByte((byte)Type);
            w.WriteVector3(Position); w.WriteVector3(Velocity); w.WriteQuaternion(Rotation);
            w.WriteSingle(Health); w.WriteSingle(MaxHealth); w.WriteByte(State);
        }

        public static CreatureState Read(PacketReader r)
        {
            return new CreatureState
            {
                CreatureId = r.ReadUInt16(),
                Type = (CreatureType)r.ReadByte(),
                Position = r.ReadVector3(),
                Velocity = r.ReadVector3(),
                Rotation = r.ReadQuaternion(),
                Health = r.ReadSingle(),
                MaxHealth = r.ReadSingle(),
                State = r.ReadByte(),
            };
        }
    }

    public static byte[] CreatureStateSync(IReadOnlyList<CreatureState> creatures)
    {
        var w = new PacketWriter(PacketType.CreatureState, 16 + creatures.Count * 64);
        w.WriteByte((byte)creatures.Count);
        foreach (var c in creatures) c.Write(w);
        return w.ToArray();
    }
    public static List<CreatureState> ReadCreatureStateSync(PacketReader r)
    {
        int n = r.ReadByte();
        var list = new List<CreatureState>(n);
        for (int i = 0; i < n; i++) list.Add(CreatureState.Read(r));
        return list;
    }

    public struct WorldObjectState
    {
        public ushort ObjectId;
        public ushort TypeId; // resource node type, etc.
        public Vector3 Position;
        public byte State; // 0=intact, 1=harvested, 2=destroyed

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(ObjectId); w.WriteUInt16(TypeId);
            w.WriteVector3(Position); w.WriteByte(State);
        }

        public static WorldObjectState Read(PacketReader r)
        {
            return new WorldObjectState
            {
                ObjectId = r.ReadUInt16(),
                TypeId = r.ReadUInt16(),
                Position = r.ReadVector3(),
                State = r.ReadByte(),
            };
        }
    }

    public static byte[] WorldObjectStateSync(IReadOnlyList<WorldObjectState> objects)
    {
        var w = new PacketWriter(PacketType.WorldObjectState, 16 + objects.Count * 24);
        w.WriteByte((byte)objects.Count);
        foreach (var o in objects) o.Write(w);
        return w.ToArray();
    }
    public static List<WorldObjectState> ReadWorldObjectStateSync(PacketReader r)
    {
        int n = r.ReadByte();
        var list = new List<WorldObjectState>(n);
        for (int i = 0; i < n; i++) list.Add(WorldObjectState.Read(r));
        return list;
    }

    public struct PlayerVitals
    {
        public float Health;
        public float Oxygen;
        public float Food;
        public float Water;
        public byte StatusFlags; // bit 0=poisoned, bit 1=burning, bit 2=frozen, bit 3=drowning

        public static PlayerVitals Default => new() { Health = 100, Oxygen = 45, Food = 100, Water = 100 };

        public void Write(PacketWriter w)
        {
            w.WriteSingle(Health); w.WriteSingle(Oxygen); w.WriteSingle(Food); w.WriteSingle(Water);
            w.WriteByte(StatusFlags);
        }

        public static PlayerVitals Read(PacketReader r)
        {
            return new PlayerVitals
            {
                Health = r.ReadSingle(), Oxygen = r.ReadSingle(), Food = r.ReadSingle(), Water = r.ReadSingle(),
                StatusFlags = r.ReadByte(),
            };
        }
    }

    public static byte[] PlayerVitalsUpdate(ushort playerId, PlayerVitals v)
    {
        var w = new PacketWriter(PacketType.PlayerVitals, 16);
        w.WriteUInt16(playerId); v.Write(w);
        return w.ToArray();
    }
    public static (ushort PlayerId, PlayerVitals Vitals) ReadPlayerVitals(PacketReader r) => (r.ReadUInt16(), PlayerVitals.Read(r));

    public struct PlayerRespawn
    {
        public ushort PlayerId;
        public Vector3 Position;
        public Quaternion Rotation;
        public byte Reason; // 0=manual, 1=death, 2=server reset

        public void Write(PacketWriter w)
        {
            w.WriteUInt16(PlayerId);
            w.WriteVector3(Position); w.WriteQuaternion(Rotation);
            w.WriteByte(Reason);
        }

        public static PlayerRespawn Read(PacketReader r)
        {
            return new PlayerRespawn
            {
                PlayerId = r.ReadUInt16(),
                Position = r.ReadVector3(),
                Rotation = r.ReadQuaternion(),
                Reason = r.ReadByte(),
            };
        }
    }

    public static byte[] PlayerRespawnSync(PlayerRespawn r)
    {
        var w = new PacketWriter(PacketType.PlayerRespawn, 32);
        r.Write(w);
        return w.ToArray();
    }
    public static PlayerRespawn ReadPlayerRespawn(PacketReader r) => PlayerRespawn.Read(r);
}
