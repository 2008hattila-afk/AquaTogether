using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace AquaTogether.Shared;

/// <summary>Little-endian binary writer for a single packet. First byte is the packet type.</summary>
public sealed class PacketWriter
{
    private byte[] _buf;
    private int _len;

    public PacketWriter(PacketType type, int capacity = 64)
    {
        _buf = new byte[Math.Max(capacity, 8)];
        WriteByte((byte)type);
    }

    private void Ensure(int extra)
    {
        if (_len + extra <= _buf.Length) return;
        Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _len + extra));
    }

    public void WriteByte(byte v) { Ensure(1); _buf[_len++] = v; }
    public void WriteBool(bool v) => WriteByte(v ? (byte)1 : (byte)0);
    public void WriteUInt16(ushort v) { Ensure(2); BinaryPrimitives.WriteUInt16LittleEndian(_buf.AsSpan(_len), v); _len += 2; }
    public void WriteInt32(int v) { Ensure(4); BinaryPrimitives.WriteInt32LittleEndian(_buf.AsSpan(_len), v); _len += 4; }
    public void WriteUInt32(uint v) { Ensure(4); BinaryPrimitives.WriteUInt32LittleEndian(_buf.AsSpan(_len), v); _len += 4; }
    public void WriteInt64(long v) { Ensure(8); BinaryPrimitives.WriteInt64LittleEndian(_buf.AsSpan(_len), v); _len += 8; }
    public void WriteSingle(float v) { Ensure(4); BinaryPrimitives.WriteSingleLittleEndian(_buf.AsSpan(_len), v); _len += 4; }

    public void WriteBytes(ReadOnlySpan<byte> data)
    {
        if (data.Length > ushort.MaxValue) throw new ArgumentException("Byte block too large");
        WriteUInt16((ushort)data.Length);
        Ensure(data.Length);
        data.CopyTo(_buf.AsSpan(_len));
        _len += data.Length;
    }

    public void WriteString(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s ?? string.Empty);
        WriteBytes(bytes);
    }

    public void WriteVector3(Vector3 v) { WriteSingle(v.X); WriteSingle(v.Y); WriteSingle(v.Z); }
    public void WriteQuaternion(Quaternion q) { WriteSingle(q.X); WriteSingle(q.Y); WriteSingle(q.Z); WriteSingle(q.W); }

    public byte[] ToArray()
    {
        var r = new byte[_len];
        Buffer.BlockCopy(_buf, 0, r, 0, _len);
        return r;
    }
}

/// <summary>Bounds-checked reader. Every malformed input results in a ProtocolException, never an unchecked crash.</summary>
public sealed class PacketReader
{
    private readonly byte[] _data;
    private int _pos;

    public PacketType Type { get; }
    public int Remaining => _data.Length - _pos;

    public PacketReader(byte[] data)
    {
        if (data == null || data.Length == 0) throw new ProtocolException("Empty packet");
        _data = data;
        Type = (PacketType)data[0];
        _pos = 1;
    }

    private void Need(int n)
    {
        if (n < 0 || _pos + n > _data.Length) throw new ProtocolException("Packet truncated");
    }

    public byte ReadByte() { Need(1); return _data[_pos++]; }
    public bool ReadBool()
    {
        var b = ReadByte();
        if (b > 1) throw new ProtocolException("Invalid bool");
        return b == 1;
    }
    public ushort ReadUInt16() { Need(2); var v = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(_pos)); _pos += 2; return v; }
    public int ReadInt32() { Need(4); var v = BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(_pos)); _pos += 4; return v; }
    public uint ReadUInt32() { Need(4); var v = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(_pos)); _pos += 4; return v; }
    public long ReadInt64() { Need(8); var v = BinaryPrimitives.ReadInt64LittleEndian(_data.AsSpan(_pos)); _pos += 8; return v; }

    public float ReadSingle()
    {
        Need(4);
        var v = BinaryPrimitives.ReadSingleLittleEndian(_data.AsSpan(_pos));
        _pos += 4;
        if (!float.IsFinite(v)) throw new ProtocolException("Non-finite float");
        return v;
    }

    public byte[] ReadBytes(int maxLength)
    {
        int len = ReadUInt16();
        if (len > maxLength) throw new ProtocolException("Byte block exceeds limit");
        Need(len);
        var r = new byte[len];
        Buffer.BlockCopy(_data, _pos, r, 0, len);
        _pos += len;
        return r;
    }

    public string ReadString(int maxBytes)
    {
        var b = ReadBytes(maxBytes);
        try { return new UTF8Encoding(false, true).GetString(b); }
        catch (ArgumentException) { throw new ProtocolException("Invalid UTF-8"); }
    }

    public Vector3 ReadVector3() => new(ReadSingle(), ReadSingle(), ReadSingle());
    public Quaternion ReadQuaternion() => new(ReadSingle(), ReadSingle(), ReadSingle(), ReadSingle());

    /// <summary>Returns the unread remainder of the packet payload (after the type byte and any already-read fields).</summary>
    public byte[] GetRemainingPayload()
    {
        var remaining = new byte[_data.Length - _pos];
        if (remaining.Length > 0)
            Buffer.BlockCopy(_data, _pos, remaining, 0, remaining.Length);
        return remaining;
    }
}
