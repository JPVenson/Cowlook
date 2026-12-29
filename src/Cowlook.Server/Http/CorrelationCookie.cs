using Cowlook.Core.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>
/// Ties the answer of mailcow or another provider to the browser that asked. While it exists, a sign-in of this browser is unfinished.
/// </summary>
internal static class CorrelationCookie
{
    /// <summary>Signing in to cowlook.</summary>
    public const string ForSignIn = "cowlook-sign-in";

    /// <summary>Letting cowlook into a mailbox elsewhere. Both can be under way in one browser.</summary>
    public const string ForLinking = "cowlook-link";

    public static string? Read(HttpContext http, SecurityOptions security, string purpose = ForSignIn) => http.Request.Cookies[NameFor(security, purpose)];

    public static void Append(HttpContext http, SecurityOptions security, string secret, string purpose = ForSignIn)
    {
        var options = CreateOptions(security);
        options.MaxAge = MailcowSignInService.TimeLimit;
        http.Response.Cookies.Append(NameFor(security, purpose), secret, options);
    }

    public static void Delete(HttpContext http, SecurityOptions security, string purpose = ForSignIn) =>
        http.Response.Cookies.Delete(NameFor(security, purpose), CreateOptions(security));

    private static string NameFor(SecurityOptions security, string purpose) => security.AllowInsecureCookies ? purpose : $"__Host-{purpose}";

    private static CookieOptions CreateOptions(SecurityOptions security) => new()
    {
        HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = !security.AllowInsecureCookies, IsEssential = true, Path = "/"
    };
}
