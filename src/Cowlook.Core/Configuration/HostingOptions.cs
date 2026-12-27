using System.Net;

namespace Cowlook.Core.Configuration;

/// <param name="PublicUrl">The address under which users open cowlook. Never derived from request headers.</param>
/// <param name="TrustedProxies">Peers whose forwarded client address, scheme and host are believed.</param>
/// <param name="MaxUploadSize">Largest attachment in bytes.</param>
public sealed record HostingOptions(Uri PublicUrl, IReadOnlyList<IPNetwork> TrustedProxies, long MaxUploadSize)
{
    public string Origin => PublicUrl.GetLeftPart(UriPartial.Authority);

    public bool IsHttps => PublicUrl.Scheme == Uri.UriSchemeHttps;
}
