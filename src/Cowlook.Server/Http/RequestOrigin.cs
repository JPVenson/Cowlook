using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

internal static class RequestOrigin
{
    /// <summary>
    /// Whether the browser says that a page of this application sent the request. A request that carries neither
    /// fetch metadata nor an origin is refused, unlike in the framework's own check. Another address of the same installation is another origin.
    /// </summary>
    public static bool IsSameOrigin(HttpRequest request, PublicAddress address, string destination)
    {
        var headers = request.Headers;
        var hasSite = headers.TryGetValue("Sec-Fetch-Site", out var site);
        var hasOrigin = headers.TryGetValue("Origin", out var origin);
        return (hasSite || hasOrigin)
            && (!hasSite || site == "same-origin")
            && (!hasOrigin || string.Equals(origin, address.Origin, StringComparison.OrdinalIgnoreCase))
            && (!headers.TryGetValue("Sec-Fetch-Dest", out var actual) || actual == destination);
    }
}
