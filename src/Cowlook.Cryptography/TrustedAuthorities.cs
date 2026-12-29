using Cowlook.Core.Cryptography;
using Org.BouncyCastle.Pkix;

namespace Cowlook.Cryptography;

/// <summary>The authorities in the form the library wants. Reading more than a hundred certificates takes a moment, so it happens once.</summary>
internal sealed class TrustedAuthorities(ICertificateAuthorities authorities)
{
    private readonly Lazy<ISet<TrustAnchor>> _anchors = new(() => authorities.List().SelectMany(data => SecureMime.Certificates.Read(data)).Select(certificate => new TrustAnchor(certificate, null)).ToHashSet());

    public ISet<TrustAnchor> Anchors => _anchors.Value;
}
