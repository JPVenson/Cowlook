using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Cryptography;

namespace Cowlook.Cryptography.Tests;

/// <summary>An authority that issues certificates for mail. Its keys live only as long as the tests.</summary>
internal sealed class TestAuthority : ICertificateAuthorities
{
    public const string Password = "p12 Größe";
    private const string ForMail = "1.3.6.1.5.5.7.3.4";
    public const string ForServers = "1.3.6.1.5.5.7.3.1";
    private readonly X509Certificate2 _root = CreateRoot();

    public IReadOnlyList<ReadOnlyMemory<byte>> List() => [_root.RawData];

    /// <returns>A PKCS#12 file.</returns>
    public byte[] Issue(string name, string address, DateTimeOffset? from = null, DateTimeOffset? until = null, string purpose = ForMail)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddEmailAddress(address);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], false));
        using var certificate = request.Create(_root, from ?? DateTimeOffset.UtcNow.AddDays(-1), until ?? DateTimeOffset.UtcNow.AddDays(30), RandomNumberGenerator.GetBytes(8));
        using var pair = certificate.CopyWithPrivateKey(key);
        return new X509Certificate2Collection(new[] { pair, X509CertificateLoader.LoadCertificate(_root.RawData) }).Export(X509ContentType.Pkcs12, Password)!;
    }

    private static X509Certificate2 CreateRoot()
    {
        var key = RSA.Create(2048);
        var request = new CertificateRequest("O=Harbour Trust, CN=Harbour Root", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddYears(-5), DateTimeOffset.UtcNow.AddYears(5));
    }
}
