using System.Net;

namespace Cowlook.Core.Configuration;

/// <param name="PublicUrl">The address under which users open cowlook. Never derived from request headers.</param>
/// <param name="TrustedProxies">Peers whose forwarded client address, scheme and host are believed.</param>
/// <param name="MaxUploadSize">Largest attachment in bytes.</param>
public sealed record HostingOptions(Uri PublicUrl, IReadOnlyList<IPNetwork> TrustedProxies, long MaxUploadSize)
{
    /// <summary>
    /// Other addresses of the same installation, for example one for each domain. Mailcow and other providers know only <see cref="PublicUrl"/>, and
    /// so does whoever gets a link to a published calendar.
    /// </summary>
    public IReadOnlyList<Uri> AdditionalUrls { get; init; } = [];

    /// <summary>All of them, <see cref="PublicUrl"/> first.</summary>
    public IEnumerable<Uri> Urls => AdditionalUrls.Prepend(PublicUrl);

    public string Origin => OriginOf(PublicUrl);

    public static string OriginOf(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        return url.GetLeftPart(UriPartial.Authority);
    }
}
