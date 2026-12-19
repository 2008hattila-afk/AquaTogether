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
}
