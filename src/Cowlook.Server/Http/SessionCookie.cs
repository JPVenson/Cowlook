using Cowlook.Core.Repositories;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>The cookie that carries the secret of a session, and the session a request was accepted with.</summary>
internal static class SessionCookie
{
    public const string Name = "__Host-cowlook";

    /// <summary>For Development without HTTPS, where browsers refuse the name above.</summary>
    public const string InsecureName = "cowlook";

    public static void Append(HttpContext http, SecurityOptions security, CreatedSession created)
    {
        var options = CreateOptions(security);
        if (!created.Session.IsSharedComputer)
        {
            // Without an expiry the cookie ends with the browser.
            options.Expires = created.Session.AbsoluteExpiresAt;
        }

        http.Response.Cookies.Append(NameFor(security), created.Secret, options);
    }

    public static void Delete(HttpContext http, SecurityOptions security) =>
        http.Response.Cookies.Delete(NameFor(security), CreateOptions(security));

    /// <summary>Accepts the request for the session of its cookie, if that is valid.</summary>
    public static async Task<SessionValidation> AuthenticateAsync(
        HttpContext http, SecurityOptions security, ISessionService sessions)
    {
        if (http.Request.Cookies[NameFor(security)] is not { Length: > 0 } secret)
        {
            return new(Session: null);
        }

        var validation = await sessions.ValidateAsync(secret, http.RequestAborted);
        http.Features.Set(validation.Session);
        return validation;
    }

    /// <summary>The session the request was accepted for, or null.</summary>
    public static SessionDto? FindSession(HttpContext http) => http.Features.Get<SessionDto>();

    private static string NameFor(SecurityOptions security) => security.AllowInsecureCookies ? InsecureName : Name;

    private static CookieOptions CreateOptions(SecurityOptions security) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = !security.AllowInsecureCookies,
        IsEssential = true,
        Path = "/"
    };
}
