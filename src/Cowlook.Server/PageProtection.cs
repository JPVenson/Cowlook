using System.Security.Cryptography;
using Cowlook.Core;
using Cowlook.Persistence.Repositories;
using Cowlook.Server.Components;
using Microsoft.AspNetCore.Components.Endpoints;

namespace Cowlook.Server;

internal sealed class PageProtection(RequestDelegate next, IConfiguration configuration)
{
    internal const string Nonce = "cowlook.nonce";
    internal const string Theme = "cowlook.theme";
    internal const string Language = "cowlook.language";
    private readonly bool _upgrade = CowlookOptionsValidator.PublicUrl(configuration).Scheme == Uri.UriSchemeHttps;

    public async Task InvokeAsync(HttpContext context, ICowlookRepository repository)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";

        var page = context.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>()?.Type;
        if (page is not null || context.Request.Path.StartsWithSegments("/api")
            || context.Request.Path.StartsWithSegments("/auth"))
        {
            headers.XFrameOptions = "DENY";
            headers["X-Robots-Tag"] = "noindex, nofollow";
            headers.CacheControl = "no-cache, no-store";
            headers.Pragma = "no-cache";
            headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; sandbox";
        }

        if (page is not null)
        {
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            if (page == typeof(Login))
            {
                // Preserve the origin on the same-origin antiforgery form POST.
                headers["Referrer-Policy"] = "same-origin";
                headers.ContentSecurityPolicy = "default-src 'none'; style-src 'self'; img-src 'self'; "
                    + "form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
            }
            else
            {
                if (context.Request.Cookies[SessionCookie.Name] is not { } secret
                    || repository.FindSession(secret) is not { } session)
                {
                    context.Response.Redirect("/login");
                    return;
                }

                var settings = repository.GetSettings(new(session.PrincipalId)).ExplicitValues;
                context.Items[Theme] = SettingsPatch.Effective(settings, "appearance.theme");
                context.Items[Language] = SettingsPatch.Effective(settings, "general.language");
                var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
                context.Items[Nonce] = nonce;
                headers.ContentSecurityPolicy = $"default-src 'none'; script-src 'self' 'wasm-unsafe-eval' 'nonce-{nonce}'; "
                    + "style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; "
                    + "connect-src 'self'; frame-src 'self'; worker-src 'self'; manifest-src 'self'; "
                    + "base-uri 'self'; form-action 'none'; frame-ancestors 'none'; object-src 'none';"
                    + (_upgrade ? " upgrade-insecure-requests;" : "");
            }
        }
        await next(context);
    }
}
