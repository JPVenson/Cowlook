using Cowlook.Core.Configuration;
using Cowlook.Server.Services;

namespace Cowlook.Server.Http;

/// <summary>Finds out which of the configured addresses a request came for. The request only chooses among them, and no link is ever made of what it says.</summary>
internal sealed class PublicAddressMiddleware(RequestDelegate next, HostingOptions hosting)
{
    public Task InvokeAsync(HttpContext context, PublicAddress address)
    {
        address.Value = Find(hosting, context.Request.Host);
        return next(context);
    }

    /// <summary>Some proxies pass on the name without the port.</summary>
    public static Uri Find(HostingOptions hosting, HostString host) =>
        hosting.Urls.FirstOrDefault(url => url.Host.Equals(host.Host, StringComparison.OrdinalIgnoreCase) && url.Port == (host.Port ?? (url.IsDefaultPort ? url.Port : -1)))
            ?? hosting.Urls.FirstOrDefault(url => url.Host.Equals(host.Host, StringComparison.OrdinalIgnoreCase)) ?? hosting.PublicUrl;
}
