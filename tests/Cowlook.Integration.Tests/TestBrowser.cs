using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Server.Services.Notices;

namespace Cowlook.Integration.Tests;

/// <summary>The half of a push message a browser has: it makes the keys and reads what comes.</summary>
internal sealed class TestBrowser : IDisposable
{
    private readonly ECDiffieHellman _pair = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    private readonly byte[] _secret = RandomNumberGenerator.GetBytes(16);

    public string Path { get; } = $"/fcm/send/{Guid.NewGuid():N}";

    private byte[] Key => PushCipher.ToPoint(_pair.ExportParameters(includePrivateParameters: false));

    public NoticeTargetRequest Request(bool showsDetails = true, string language = "en") =>
        new($"https://fcm.googleapis.com{Path}", Base64Url.EncodeToString(Key), Base64Url.EncodeToString(_secret), "Europe/Berlin", language, showsDetails);

    /// <summary>Reads it as RFC 8291 tells browsers to.</summary>
    public Notice Read(byte[] content)
    {
        var (salt, size, length) = (content[..16], BinaryPrimitives.ReadUInt32BigEndian(content.AsSpan(16)), content[20]);
        var (sender, record) = (content[21..(21 + length)], content[(21 + length)..]);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)record.Length, size);
        using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = sender[1..33], Y = sender[33..] } });
        var input = HKDF.DeriveKey(HashAlgorithmName.SHA256, _pair.DeriveRawSecretAgreement(other.PublicKey), 32, _secret, [.. "WebPush: info\0"u8, .. Key, .. sender]);
        using var cipher = new AesGcm(HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 16, salt, [.. "Content-Encoding: aes128gcm\0"u8]), 16);
        var text = new byte[record.Length - 16];
        cipher.Decrypt(HKDF.DeriveKey(HashAlgorithmName.SHA256, input, 12, salt, [.. "Content-Encoding: nonce\0"u8]), record.AsSpan(..^16), record.AsSpan(^16..), text);
        return JsonSerializer.Deserialize<Notice>(text.AsSpan(..^1), JsonSerializerOptions.Web)!;
    }

    public void Dispose() => _pair.Dispose();
}
