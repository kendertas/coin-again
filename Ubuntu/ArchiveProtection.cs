using System.Security.Cryptography;

namespace Portfolio;

internal static class ArchiveProtection
{
    static ReadOnlySpan<byte> Header => "CAG1"u8;
    static byte[] key = [];
    internal static void Unlock(string encoded)
    {
        key = Convert.FromBase64String(encoded);
        if (key.Length != 32) throw new CryptographicException("Invalid wallet key.");
    }
    internal static byte[] Protect(byte[] plain)
    {
        var result = new byte[32 + plain.Length];
        Header.CopyTo(result);
        var nonce = result.AsSpan(4, 12);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(key, 16);
        cipher.Encrypt(nonce, plain, result.AsSpan(32), result.AsSpan(16, 16), Header);
        return result;
    }
    internal static byte[] Unprotect(byte[] data)
    {
        if (data.Length < 32 || !data.AsSpan(0, 4).SequenceEqual(Header))
            throw new CryptographicException("Unknown wallet archive.");
        var plain = new byte[data.Length - 32];
        using var cipher = new AesGcm(key, 16);
        cipher.Decrypt(data.AsSpan(4, 12), data.AsSpan(32), data.AsSpan(16, 16), plain, Header);
        return plain;
    }
}
