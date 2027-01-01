using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services;

/// <summary>
/// Mailcow and other providers send a browser back to one registered address only, that of <see cref="HostingOptions.PublicUrl"/>. Whoever has
/// begun at another one is sent on from there, because only there is the cookie that belongs to the answer. So nobody has to register more than
/// one address. The state says where: it is a mark of a configured address, and nothing else can be a target.
/// </summary>
internal static class ReturnRelay
{
    /// <summary>Set by the one who sends on, so that a proxy that hides the address cannot make a circle of it.</summary>
    public const string Parameter = "relayed";

    private const char Separator = '.';

    public static string Mark(string state, Uri address, HostingOptions hosting) => address == hosting.PublicUrl ? state : $"{state}{Separator}{KeyOf(address)}";

    /// <summary>The state without the mark.</summary>
    public static string? Unmark(string? state) => state?.Split(Separator)[0];

    /// <returns>Where the browser has to go with the answer, or null if it is there.</returns>
    public static Uri? FindTarget(string? state, Uri address, HostingOptions hosting) => state?.Split(Separator) is [_, var key]
        ? hosting.AdditionalUrls.FirstOrDefault(url => KeyOf(url) == key) is { } target && target != address ? target : null : null;

    private static string KeyOf(Uri address) => Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(address.Authority)).AsSpan(0, 9));
}
