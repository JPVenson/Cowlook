using Cowlook.Contracts;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Components.Endpoints;

namespace Cowlook.Server.Http;

/// <summary>Sets the security headers every response has. Pages get their own content policy afterwards.</summary>
internal sealed class ResponseHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        Apply(context);
        return next(context);
    }

    public static void Apply(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";

        var isApi = context.Request.Path.StartsWithSegments("/api");
        if (isApi)
        {
            headers[ApiHeaders.Build] = BuildInfo.Id;
        }

        if (isApi || context.Request.Path.StartsWithSegments("/auth") || FindPage(context) is not null)
        {
            headers.XFrameOptions = "DENY";
            headers["X-Robots-Tag"] = "noindex, nofollow";
            headers.CacheControl = "no-cache, no-store";
            headers.Pragma = "no-cache";
            headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; sandbox";
        }
    }

    /// <summary>The Razor page the request was routed to, if any.</summary>
    public static Type? FindPage(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>()?.Type;
}
