using Cowlook.Core.Repositories;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>The cookie that carries the secret of a session, and the session a request was accepted with.</summary>
internal static class SessionCookie
{
    public const string Name = "cowlook_session";

    public static void Append(HttpContext http, HostingOptions hosting, CreatedSession created)
    {
        var options = CreateOptions(http, hosting);
        if (!created.Session.IsSharedComputer)
        {
            // Without an expiry the cookie ends with the browser.
            options.Expires = created.Session.AbsoluteExpiresAt;
        }

        http.Response.Cookies.Append(Name, created.Secret, options);
    }

    public static void Delete(HttpContext http, HostingOptions hosting) =>
        http.Response.Cookies.Delete(Name, CreateOptions(http, hosting));

    /// <summary>Accepts the request for the session of its cookie. Returns null if there is no valid one.</summary>
    public static async Task<SessionDto?> AuthenticateAsync(HttpContext http, ISessionService sessions)
    {
        if (http.Request.Cookies[Name] is not { Length: > 0 } secret
            || await sessions.FindAsync(secret, http.RequestAborted) is not { } session)
        {
            return null;
        }

        http.Features.Set(session);
        return session;
    }

    public static SessionDto GetSession(HttpContext http) =>
        http.Features.Get<SessionDto>() ?? throw new InvalidOperationException("The request was not authenticated.");

    private static CookieOptions CreateOptions(HttpContext http, HostingOptions hosting) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = hosting.IsHttps || http.Request.IsHttps,
        IsEssential = true,
        Path = "/"
    };
}
