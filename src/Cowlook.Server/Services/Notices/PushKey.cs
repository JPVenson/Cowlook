using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cowlook.Core.Configuration;
using Microsoft.AspNetCore.DataProtection;

namespace Cowlook.Server.Services.Notices;

/// <summary>
/// The key with which this server proves to a push service that it is the one the browser has agreed to (RFC 8292). It is made once and lies
/// encrypted beside the key ring. If it gets lost, browsers agree anew the next time somebody opens cowlook.
/// </summary>
internal sealed class PushKey(KeyRingOptions ring, HostingOptions hosting, IDataProtectionProvider protection, TimeProvider clock) : IDisposable
{
    private const string FileName = "push.key";
    private static readonly TimeSpan Validity = TimeSpan.FromHours(12);

    private readonly Lazy<ECDsa> _pair = new(() => Open(Path.Combine(ring.Directory, FileName), protection.CreateProtector("key for push services")));

    /// <summary>The public half as browsers want it.</summary>
    public string Public => Base64Url.EncodeToString(PushCipher.ToPoint(_pair.Value.ExportParameters(includePrivateParameters: false)));

    /// <summary>The value of the header <c>Authorization</c> for a push service.</summary>
    public string Sign(Uri endpoint)
    {
        var claims = new
        {
            aud = endpoint.GetLeftPart(UriPartial.Authority),
            exp = (clock.GetUtcNow() + Validity).ToUnixTimeSeconds(),
            sub = hosting.PublicUrl.AbsoluteUri
        };
        var text = $"{Encode("""{"typ":"JWT","alg":"ES256"}"""u8)}.{Encode(JsonSerializer.SerializeToUtf8Bytes(claims))}";
        return $"vapid t={text}.{Encode(_pair.Value.SignData(Encoding.ASCII.GetBytes(text), HashAlgorithmName.SHA256))}, k={Public}";
    }

    public void Dispose()
    {
        if (_pair.IsValueCreated)
        {
            _pair.Value.Dispose();
        }
    }

    private static string Encode(ReadOnlySpan<byte> data) => Base64Url.EncodeToString(data);

    private static ECDsa Open(string path, IDataProtector protector)
    {
        var pair = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        try
        {
            pair.ImportPkcs8PrivateKey(protector.Unprotect(File.ReadAllBytes(path)), out _);
            return pair;
        }
        catch (Exception exception) when (exception is FileNotFoundException or CryptographicException)
        {
            // None yet, or one that nobody can read any more.
            var next = path + ".new";
            File.WriteAllBytes(next, protector.Protect(pair.ExportPkcs8PrivateKey()));
            File.Move(next, path, overwrite: true);
            return pair;
        }
    }
}
