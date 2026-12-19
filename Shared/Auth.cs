using System.Security.Cryptography;
using System.Text;

namespace AquaTogether.Shared;

/// <summary>
/// Challenge-response password proof: the password itself is never sent over the wire.
/// proof = HMAC-SHA256(PBKDF2(password), nonce). NOTE: the transport is NOT encrypted (see docs).
/// </summary>
public static class Auth
{
    private static readonly byte[] Salt = Encoding.UTF8.GetBytes("AquaTogether.Auth.v1");

    public static byte[] DeriveKey(string password)
        => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password ?? string.Empty), Salt, 20000, HashAlgorithmName.SHA256, 32);

    public static byte[] ComputeProof(byte[] derivedKey, byte[] nonce) => HMACSHA256.HashData(derivedKey, nonce);

    public static byte[] ComputeProof(string password, byte[] nonce) => ComputeProof(DeriveKey(password), nonce);

    public static bool Verify(byte[] derivedKey, byte[] nonce, byte[] proof)
        => proof.Length == ProtocolInfo.ProofSize && CryptographicOperations.FixedTimeEquals(ComputeProof(derivedKey, nonce), proof);

    public static byte[] RandomBytes(int n) => RandomNumberGenerator.GetBytes(n);

    public static byte[] HashToken(byte[] token) => SHA256.HashData(token);
}

public static class NameRules
{
    /// <summary>Letters, digits, space, underscore, dash; trimmed; 2-24 chars.</summary>
    public static bool TryNormalize(string? raw, out string name)
    {
        name = (raw ?? string.Empty).Trim();
        if (name.Length < ProtocolInfo.MinNameLength || name.Length > ProtocolInfo.MaxNameLength) return false;
        foreach (var c in name)
            if (!(char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-')) return false;
        if (name.Contains("  ")) return false;
        return true;
    }
}
