using Cowlook.Core.Cryptography;
using MimeKit.Cryptography;
using Org.BouncyCastle.Asn1.Pkcs;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Pkix;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Utilities.Collections;
using Org.BouncyCastle.X509;
using Org.BouncyCastle.X509.Store;
using KeyException = Cowlook.Core.Cryptography.KeyException;

namespace Cowlook.Cryptography.SecureMime;

/// <summary>Reads certificates and what they may be used for. The binary form of cowlook is the certificate followed by those that vouch for it.</summary>
internal static class Certificates
{
    /// <summary>Mail address in the list of names a certificate stands for (RFC 5280, 4.2.1.6).</summary>
    private const int MailName = 1;

    private const int MaxChain = 10;

    public static IReadOnlyList<X509Certificate> Read(ReadOnlyMemory<byte> data)
    {
        try
        {
            using var stream = new MemoryStream(data.ToArray());
            return [.. new X509CertificateParser().ReadCertificates(stream)];
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return [];
        }
    }

    public static byte[] Write(IEnumerable<X509Certificate> chain) => [.. chain.Take(MaxChain).SelectMany(certificate => certificate.GetEncoded())];

    /// <exception cref="KeyException"/>
    public static IReadOnlyList<KeyPair> ReadPairs(ReadOnlyMemory<byte> file, string password, DateTimeOffset now)
    {
        var store = new Pkcs12StoreBuilder().Build();
        try
        {
            using var stream = new MemoryStream(file.ToArray());
            store.Load(stream, password.ToCharArray());
        }
        catch (IOException exception)
        {
            // The library has one exception for both, with this text for the usual one.
            throw new KeyException(exception.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ? KeyProblem.WrongPassword : KeyProblem.Unreadable, exception);
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            throw new KeyException(KeyProblem.Unreadable, exception);
        }

        return [.. store.Aliases.Where(store.IsKeyEntry).Select(alias => (Key: store.GetKey(alias).Key, Chain: store.GetCertificateChain(alias)))
            .Where(entry => entry.Chain is { Length: > 0 })
            .Select(entry => new KeyPair(Describe([.. entry.Chain.Select(item => item.Certificate)], now), PrivateKeyInfoFactory.CreatePrivateKeyInfo(entry.Key).GetEncoded()))];
    }

    public static AsymmetricKeyParameter ReadSecret(ReadOnlyMemory<byte> secret) => PrivateKeyFactory.CreateKey(PrivateKeyInfo.GetInstance(secret.ToArray()));

    public static byte[] Export(IReadOnlyList<X509Certificate> chain, ReadOnlyMemory<byte> secret, string password)
    {
        // AES and SHA-256, which every system of the last years reads. The default of the library is far older.
        var store = new Pkcs12StoreBuilder().SetKeyAlgorithm(Org.BouncyCastle.Asn1.Nist.NistObjectIdentifiers.IdAes256Cbc, PkcsObjectIdentifiers.IdHmacWithSha256)
            .SetCertAlgorithm(Org.BouncyCastle.Asn1.Nist.NistObjectIdentifiers.IdAes256Cbc, PkcsObjectIdentifiers.IdHmacWithSha256).Build();
        store.SetKeyEntry(chain[0].GetCommonName() is { Length: > 0 } name ? name : "certificate", new AsymmetricKeyEntry(ReadSecret(secret)), [.. chain.Select(certificate => new X509CertificateEntry(certificate))]);
        using var target = new MemoryStream();
        store.Save(target, password.ToCharArray(), new SecureRandom());
        return target.ToArray();
    }

    /// <param name="chain">The certificate itself comes first.</param>
    public static KeyDescription Describe(IReadOnlyList<X509Certificate> chain, DateTimeOffset now)
    {
        var certificate = chain[0];
        var addresses = AddressesOf(certificate);
        var isValid = certificate.IsValid(now.UtcDateTime) && IsForMail(certificate);
        var usage = certificate.GetKeyUsageFlags();
        return new(KeyKinds.SecureMime, FingerprintOf(certificate), certificate.GetCommonName() is { Length: > 0 } name ? name : addresses.FirstOrDefault() ?? "", addresses, AlgorithmOf(certificate),
            certificate.IsSelfSigned() ? null : IssuerOf(certificate), new(DateTime.SpecifyKind(certificate.NotBefore, DateTimeKind.Utc)), new DateTimeOffset(DateTime.SpecifyKind(certificate.NotAfter, DateTimeKind.Utc)),
            isValid && Allows(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation), isValid && Allows(X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.KeyAgreement), Write(chain), []);

        bool Allows(X509KeyUsageFlags wanted) => usage == X509KeyUsageFlags.None || (usage & wanted) != 0;
    }

    public static bool HasTrustedIssuer(IReadOnlyList<X509Certificate> chain, ISet<TrustAnchor> anchors, DateTimeOffset now)
    {
        var parameters = new PkixBuilderParameters(anchors, new X509CertStoreSelector { Certificate = chain[0] }) { IsRevocationEnabled = false, Date = now.UtcDateTime };
        parameters.AddStoreCert(CollectionUtilities.CreateStore(chain));
        try
        {
            return IsForMail(chain[0]) && new PkixCertPathBuilder().Build(parameters) is not null;
        }
        catch (Exception exception) when (Broken.Matches(exception))
        {
            return false;
        }
    }

    /// <summary>A certificate for a web server proves nothing about mail, even if the same authority has issued it.</summary>
    public static bool IsForMail(X509Certificate certificate) =>
        certificate.GetExtendedKeyUsage() is not { Count: > 0 } purposes || purposes.Contains(KeyPurposeID.id_kp_emailProtection) || purposes.Contains(KeyPurposeID.AnyExtendedKeyUsage);

    public static string FingerprintOf(X509Certificate certificate) => Convert.ToHexString(DigestUtilities.CalculateDigest("SHA-256", certificate.GetEncoded()));

    private static string[] AddressesOf(X509Certificate certificate)
    {
        var names = certificate.GetSubjectAlternativeNames()?.Where(name => name is [int type, string, ..] && type == MailName).Select(name => (string)name[1]) ?? [];
        return [.. names.Append(certificate.GetSubjectEmailAddress()).Where(address => address is not null && address.Contains('@')).Select(address => address.ToLowerInvariant()).Distinct(StringComparer.Ordinal)];
    }

    private static string IssuerOf(X509Certificate certificate) =>
        new[] { X509Name.O, X509Name.CN }.Select(certificate.GetIssuerNameInfo).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? certificate.IssuerDN.ToString();

    private static string AlgorithmOf(X509Certificate certificate) => certificate.GetPublicKey() switch
    {
        Org.BouncyCastle.Crypto.Parameters.RsaKeyParameters rsa => $"RSA {rsa.Modulus.BitLength}",
        Org.BouncyCastle.Crypto.Parameters.ECPublicKeyParameters curve => $"ECDSA {curve.Parameters.Curve.FieldSize}",
        var other => other.GetType().Name.Replace("PublicKeyParameters", "", StringComparison.Ordinal)
    };
}
