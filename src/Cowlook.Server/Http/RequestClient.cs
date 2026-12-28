using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

internal static class RequestClient
{
    private const int MaxUserAgent = 256;

    /// <summary>Who has sent the request, for the audit log.</summary>
    public static ClientInfo Of(HttpContext http)
    {
        var userAgent = http.Request.Headers.UserAgent.ToString();
        return new(http.Connection.RemoteIpAddress?.ToString(), userAgent.Length > MaxUserAgent ? userAgent[..MaxUserAgent] : userAgent);
    }
}
