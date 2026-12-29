using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Cowlook.Server.Services.Notices;

/// <summary>
/// Encrypts a notice for one browser (RFC 8291 with the content coding of RFC 8188). The push service in between carries it and cannot read it.
/// </summary>
internal static class PushCipher
{
    public const int KeySize = 65;
    public const int SecretSize = 16;

    /// <summary>What a push service has to accept is 4096 bytes, of which header, padding and tag need some.</summary>
    public const int MaxText = 3800;

    private const int RecordSize = 4096;
    private const int TagSize = 16;

    /// <param name="browserKey">The public key of the browser, an uncompressed point.</param>
    /// <param name="secret">The secret of the browser.</param>
    public static byte[] Encrypt(ReadOnlySpan<byte> text, byte[] browserKey, byte[] secret)
    {
        using var pair = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return Encrypt(text, browserKey, secret, pair, RandomNumberGenerator.GetBytes(16));
    }

    /// <summary>The same with a key and a salt that are given, for the example in the standard.</summary>
    internal static byte[] Encrypt(ReadOnlySpan<byte> text, byte[] browserKey, byte[] secret, ECDiffieHellman pair, byte[] salt)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(text.Length, MaxText);
        var ownKey = ToPoint(pair.ExportParameters(includePrivateParameters: false));
        using var browser = ECDiffieHellman.Create(ReadPoint(browserKey));
        var shared = pair.DeriveRawSecretAgreement(browser.PublicKey);
        var input = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, secret, [.. "WebPush: info\0"u8, .. browserKey, .. ownKey]);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 16, salt, [.. "Content-Encoding: aes128gcm\0"u8]);
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 12, salt, [.. "Content-Encoding: nonce\0"u8]);

        // Header: salt, size of a record, own key. Then the only record: text, a mark for the last one, tag.
        var result = new byte[salt.Length + 4 + 1 + ownKey.Length + text.Length + 1 + TagSize];
        salt.CopyTo(result, 0);
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(salt.Length), RecordSize);
        result[salt.Length + 4] = (byte)ownKey.Length;
        ownKey.CopyTo(result, salt.Length + 5);
        var record = result.AsSpan(salt.Length + 5 + ownKey.Length);
        using var cipher = new AesGcm(key, TagSize);
        cipher.Encrypt(nonce, [.. text, 2], record[..^TagSize], record[^TagSize..]);
        return result;
    }

    /// <summary>Whether the bytes are a public key that can be worked with.</summary>
    public static bool IsKey(byte[] key)
    {
        try
        {
            using var pair = ECDiffieHellman.Create(ReadPoint(key));
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public static byte[] ToPoint(ECParameters key) => [4, .. key.Q.X!, .. key.Q.Y!];

    private static ECParameters ReadPoint(byte[] key) => key is [4, ..] && key.Length == KeySize
        ? new() { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = key[1..33], Y = key[33..] } }
        : throw new CryptographicException("This is no uncompressed point on P-256.");
}
