using Cowlook.Core;
using Cowlook.Persistence.Repositories;

namespace Cowlook.Server;

/// The opaque cookie is used only for the in-memory development session.
public static class SessionCookie
{
    public const string Name = "cowlook_session";

    private static readonly object Key = new();

    public static PrincipalScope GetScope(HttpContext http) => new(GetSession(http).PrincipalId);

    internal static SessionDto GetSession(HttpContext http)
        => (SessionDto)http.Items[Key]!;

    internal static void SetSession(HttpContext http, SessionDto session)
        => http.Items[Key] = session;

    internal static CookieOptions Options(bool secure) => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = secure,
        IsEssential = true,
        Path = "/"
    };
}
