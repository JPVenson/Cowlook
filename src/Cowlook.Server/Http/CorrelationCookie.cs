using Cowlook.Core.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>
/// Ties the answer of mailcow to the browser that asked. While it exists, a sign-in of this browser is unfinished.
/// </summary>
internal static class CorrelationCookie
{
    private const string Name = "__Host-cowlook-sign-in";
    private const string InsecureName = "cowlook-sign-in";

    public static string? Read(HttpContext http, SecurityOptions security) => http.Request.Cookies[NameFor(security)];

    public static void Append(HttpContext http, SecurityOptions security, string secret)
    {
        var options = CreateOptions(security);
        options.MaxAge = MailcowSignInService.TimeLimit;
        http.Response.Cookies.Append(NameFor(security), secret, options);
    }

    public static void Delete(HttpContext http, SecurityOptions security) =>
        http.Response.Cookies.Delete(NameFor(security), CreateOptions(security));

    private static string NameFor(SecurityOptions security) => security.AllowInsecureCookies ? InsecureName : Name;

    private static CookieOptions CreateOptions(SecurityOptions security) => new()
    {
        HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = !security.AllowInsecureCookies, IsEssential = true, Path = "/"
    };
}
