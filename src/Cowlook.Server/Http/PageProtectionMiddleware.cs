using System.Security.Cryptography;
using Cowlook.Server.Components;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>Sends visitors without a session to the login page and gives each page its content security policy.</summary>
internal sealed class PageProtectionMiddleware(RequestDelegate next, HostingOptions hosting, SecurityOptions security, CowlookOptions options)
{
    // A form of these pages leads to mailcow, and browsers also check the redirects that follow a form. The last ones can lead from one address of cowlook to another.
    private readonly string _formTargets = string.Join(' ', new[] { "'self'" }.Concat(options.BackEnd is { } backEnd ? [HostingOptions.OriginOf(backEnd.WebUrl)] : []).Concat(hosting.AdditionalUrls.Count == 0 ? [] : hosting.Urls.Select(HostingOptions.OriginOf)));

    public async Task InvokeAsync(HttpContext context, ISessionService sessions, ISettingsService settings, PublicAddress address)
    {
        if (ResponseHeadersMiddleware.FindPage(context) is not { } page)
        {
            await next(context);
            return;
        }

        var headers = context.Response.Headers;
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
        if (page == typeof(Login) || page == typeof(SignedOut) || page == typeof(Leave))
        {
            // The form post is checked against the origin, which the browser sends only under this policy.
            headers["Referrer-Policy"] = "same-origin";
            headers.ContentSecurityPolicy = "default-src 'none'; style-src 'self'; img-src 'self'; script-src 'self'; "
                + $"form-action {_formTargets}; base-uri 'none'; frame-ancestors 'none'";
        }
        else if ((await SessionCookie.AuthenticateAsync(context, security, sessions)).Session is { } session)
        {
            var values = (await settings.GetAsync(session.Scope, context.RequestAborted)).Values;
            var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
            context.Features.Set(new PageContext(nonce, values.Appearance.Theme, values.General.Language));
            var policy = $"default-src 'none'; script-src 'self' 'wasm-unsafe-eval' 'nonce-{nonce}'; "
                + "style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self'; "
                + "connect-src 'self'; frame-src 'self'; worker-src 'self'; manifest-src 'self'; "
                + "base-uri 'self'; form-action 'none'; frame-ancestors 'none'; object-src 'none';"
                + (address.IsHttps ? " upgrade-insecure-requests;" : "") + $" report-uri {ContentPolicyReport.Path};";
            headers.ContentSecurityPolicy = security.ReportOnlyContentPolicy ? default : policy;
            headers.ContentSecurityPolicyReportOnly = security.ReportOnlyContentPolicy ? policy : default;
        }
        else
        {
            var target = context.Request.Path + context.Request.QueryString;
            context.Response.Redirect("/" + Contracts.Routes.Login
                + (target == "/" ? "" : $"?returnPath={Uri.EscapeDataString(target)}"));
            return;
        }

        await next(context);
    }
}
