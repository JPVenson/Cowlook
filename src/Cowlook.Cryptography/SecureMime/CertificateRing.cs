using Cowlook.Core.Cryptography;
using MimeKit;
using MimeKit.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Pkix;
using Org.BouncyCastle.Utilities.Collections;
using Org.BouncyCastle.X509;

namespace Cowlook.Cryptography.SecureMime;

/// <summary>The certificates at hand for one message. Certificates found in the message help to build the chain and are forgotten with it.</summary>
internal sealed class CertificateRing : TemporarySecureMimeContext
{
    private readonly ISet<TrustAnchor> _authorities;
    private readonly (OwnKey Key, X509Certificate Certificate)[] _own;

    public CertificateRing(KeyRing keys, ISet<TrustAnchor> authorities)
    {
        _authorities = authorities;
        _own = [.. keys.Own.Where(key => key.Kind == KeyKinds.SecureMime).SelectMany(key => Certificates.Read(key.PublicData).Take(1).Select(certificate => (key, certificate)))];

        // Asking an authority about every opened message would tell it who reads what.
        CheckCertificateRevocation = false;
    }

    /// <summary>Own keys that would have helped but are locked.</summary>
    public HashSet<Guid> Missing { get; } = [];

    /// <summary>One of the own keys fitted, whatever came out of it.</summary>
    public bool HasOpened { get; private set; }

    protected override ISet<TrustAnchor> GetTrustedAnchors() => _authorities;

    protected override AsymmetricKeyParameter? GetPrivateKey(ISelector<X509Certificate> selector)
    {
        foreach (var (key, certificate) in _own.Where(entry => selector.Match(entry.Certificate)))
        {
            if (key.Secret is { } secret)
            {
                HasOpened = true;
                return Certificates.ReadSecret(secret);
            }

            Missing.Add(key.Id);
        }

        return null;
    }
}
