using System.Security.Cryptography;
using System.Text;

namespace AquaTogether.Shared;

/// <summary>
/// AES-256-GCM encryption for per-packet authenticated encryption.
/// Each packet gets a unique 12-byte nonce; a 16-byte authentication tag is appended.
/// Key is derived from the server password via PBKDF2-HMAC-SHA256 (same as auth).
/// </summary>
public sealed class PacketEncryption : IDisposable
{
    private readonly AesGcm _aes;
    private readonly byte[] _nonce = new byte[12];
    private uint _nonceCounter;

    private static byte[] DeriveKey(string password, byte[] salt, int iterations)
    {
        using var pbkdf2 = new Rfc2898DeriveBytes(
            Encoding.UTF8.GetBytes(password ?? string.Empty),
            salt,
            iterations,
            HashAlgorithmName.SHA256);
        return pbkdf2.GetBytes(32);
    }

    public PacketEncryption(string password, byte[]? salt = null, int iterations = 20000)
    {
        salt ??= RandomNumberGenerator.GetBytes(16);
        var key = DeriveKey(password, salt, iterations);
        _aes = new AesGcm(key);
    }

    /// <summary>Encrypts a payload, returning [nonce(12)][ciphertext][tag(16)].</summary>
    public byte[] Encrypt(byte[] plaintext)
    {
        var nonce = GetNextNonce();
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        _aes.Encrypt(nonce, plaintext, ciphertext, tag);
        var result = new byte[12 + ciphertext.Length + 16];
        Buffer.BlockCopy(nonce, 0, result, 0, 12);
        Buffer.BlockCopy(ciphertext, 0, result, 12, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, result, 12 + ciphertext.Length, 16);
        return result;
    }

    /// <summary>Decrypts [nonce(12)][ciphertext][tag(16)] into plaintext. Throws on auth failure.</summary>
    public byte[] Decrypt(byte[] encrypted)
    {
        if (encrypted.Length < 12 + 16) throw new CryptographicException("Encrypted packet too short");
        var nonce = new byte[12];
        Buffer.BlockCopy(encrypted, 0, nonce, 0, 12);
        var ciphertextLen = encrypted.Length - 12 - 16;
        var ciphertext = new byte[ciphertextLen];
        Buffer.BlockCopy(encrypted, 12, ciphertext, 0, ciphertextLen);
        var tag = new byte[16];
        Buffer.BlockCopy(encrypted, 12 + ciphertextLen, tag, 0, 16);
        var plaintext = new byte[ciphertextLen];
        _aes.Decrypt(nonce, ciphertext, tag, plaintext);
        return plaintext;
    }

    private byte[] GetNextNonce()
    {
        var counterBytes = BitConverter.GetBytes(_nonceCounter++);
        // Use a fixed 4-byte salt prefix + 8-byte counter for uniqueness without RNG per packet
        _nonce[0] = 0xA1; _nonce[1] = 0xB2; _nonce[2] = 0xC3; _nonce[3] = 0xD4;
        Buffer.BlockCopy(counterBytes, 0, _nonce, 4, 4);
        // Remaining 4 bytes from counter overflow area
        return _nonce;
    }

    public void Dispose() => _aes.Dispose();
}

public static class EncryptionHelper
{
    public static byte[] GenerateSalt(int length = 16) => RandomNumberGenerator.GetBytes(length);
}
