using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;
using AquaTogether.Shared;

namespace AquaTogether.Network;

/// <summary>
/// One framed TCP connection: [uint32 length][payload], payload[0] = PacketType.
/// Length is validated before any allocation. Sends go through a bounded queue so a slow peer cannot stall the server.
/// Optional AES-256-GCM per-packet payload encryption when a password is configured.
/// Encryption is enabled only after successful authentication (call EnableEncryption).
/// Length prefix is always unencrypted; payload is encrypted when IsEncrypted is true.
/// </summary>
public sealed class Connection : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly Channel<byte[]> _sendQueue = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(512) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource _cts = new();
    private Task? _sendTask;
    private int _closed;
    private volatile bool _completing;
    private long _lastReceiveTicks = Environment.TickCount64;
    private long _bytesSent, _bytesReceived, _packetsSent, _packetsReceived;
    private PacketEncryption? _encryption;
    private readonly string? _encryptionPassword;

    public EndPoint? RemoteEndPoint { get; }
    public string RemoteAddress { get; }
    public object? Tag { get; set; }
    public bool IsClosed => Volatile.Read(ref _closed) == 1;
    public bool IsEncrypted => _encryption != null;
    public long LastReceiveTickCount => Interlocked.Read(ref _lastReceiveTicks);
    public long BytesSent => Interlocked.Read(ref _bytesSent);
    public long BytesReceived => Interlocked.Read(ref _bytesReceived);
    public long PacketsSent => Interlocked.Read(ref _packetsSent);
    public long PacketsReceived => Interlocked.Read(ref _packetsReceived);
    public string? CloseReason { get; private set; }

    /// <summary>Raised on the receive thread for each valid (decrypted) frame.</summary>
    public event Action<Connection, PacketReader>? PacketReceived;
    public event Action<Connection, string>? Closed;

    public Connection(TcpClient tcp, string? password = null)
    {
        _tcp = tcp;
        _tcp.NoDelay = true;
        _stream = tcp.GetStream();
        _encryptionPassword = password;
        RemoteEndPoint = tcp.Client.RemoteEndPoint;
        if (RemoteEndPoint is IPEndPoint ep)
            RemoteAddress = ep.Address.IsIPv4MappedToIPv6 ? ep.Address.MapToIPv4().ToString() : ep.Address.ToString();
        else
            RemoteAddress = "unknown";
    }

    /// <summary>Enable per-packet AES-256-GCM encryption. Must be called after successful authentication.</summary>
    public void EnableEncryption()
    {
        if (_encryptionPassword != null && _encryption == null)
            _encryption = new PacketEncryption(_encryptionPassword, Auth.Salt);
    }

    public void Start()
    {
        _sendTask = Task.Run(SendLoop);
        _ = Task.Run(ReceiveLoop);
    }

    public void Send(byte[] payload)
    {
        if (IsClosed || _completing) return;
        if (payload.Length == 0 || payload.Length > ProtocolInfo.MaxPacketSize)
            throw new ArgumentException("Invalid payload size");

        var wirePayload = _encryption != null ? _encryption.Encrypt(payload) : payload;

        if (!_sendQueue.Writer.TryWrite(wirePayload) && !IsClosed && !_completing)
            Close("Send queue overflow (peer too slow)");
    }

    private async Task SendLoop()
    {
        var header = new byte[4];
        try
        {
            await foreach (var wirePayload in _sendQueue.Reader.ReadAllAsync(_cts.Token))
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)wirePayload.Length);
                await _stream.WriteAsync(header, _cts.Token);
                await _stream.WriteAsync(wirePayload, _cts.Token);
                Interlocked.Add(ref _bytesSent, 4L + wirePayload.Length);
                Interlocked.Increment(ref _packetsSent);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex) { Close("Send error: " + ex.Message); }
    }

    private async Task ReceiveLoop()
    {
        var header = new byte[4];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                if (!await ReadExactAsync(header, 4)) { Close("Remote closed connection"); return; }
                uint len = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header);
                if (len == 0 || len > ProtocolInfo.MaxEncryptedPacketSize) { Close($"Invalid frame length {len}"); return; }
                var wirePayload = new byte[len];
                if (!await ReadExactAsync(wirePayload, (int)len)) { Close("Remote closed connection"); return; }

                var payload = _encryption != null ? _encryption.Decrypt(wirePayload) : wirePayload;

                Interlocked.Exchange(ref _lastReceiveTicks, Environment.TickCount64);
                Interlocked.Add(ref _bytesReceived, 4L + len);
                Interlocked.Increment(ref _packetsReceived);

                PacketReader reader;
                try
                {
                    reader = new PacketReader(payload);
                    PacketReceived?.Invoke(this, reader);
                }
                catch (ProtocolException ex) { Close("Protocol violation: " + ex.Message); return; }
                catch (CryptographicException ex) { Close("Decryption failed: " + ex.Message); return; }
                catch (Exception ex) { Close("Handler error: " + ex.GetType().Name + ": " + ex.Message); return; }
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex) { Close("Receive error: " + ex.Message); }
    }

    private async Task<bool> ReadExactAsync(byte[] buf, int count)
    {
        int off = 0;
        while (off < count)
        {
            int n = await _stream.ReadAsync(buf.AsMemory(off, count - off), _cts.Token);
            if (n == 0) return false;
            off += n;
        }
        return true;
    }

    public async Task CloseGracefullyAsync(string reason, int flushMs = 300)
    {
        _completing = true;
        _sendQueue.Writer.TryComplete();
        if (_sendTask != null)
        {
            try { await Task.WhenAny(_sendTask, Task.Delay(flushMs)); } catch { }
        }
        else
        {
            await Task.Delay(flushMs);
        }
        Close(reason);
    }

    public void Close(string reason)
    {
        if (Interlocked.Exchange(ref _closed, 1) == 1) return;
        CloseReason = reason;
        try { _sendQueue.Writer.TryComplete(); } catch { }
        try { _cts.Cancel(); } catch { }
        try { _tcp.Close(); } catch { }
        try { Closed?.Invoke(this, reason); } catch { }
    }

    public void Dispose()
    {
        Close("Disposed");
        _cts.Dispose();
        _encryption?.Dispose();
    }
}
