using Cowlook.Core;
using Cowlook.Persistence.Repositories;
using Microsoft.AspNetCore.Http.Features;

namespace Cowlook.Server;

internal sealed class RequestProtection(ICowlookRepository repository, IConfiguration configuration) : IEndpointFilter
{
    private readonly string _origin = GetOrigin(configuration);

    internal sealed class Bootstrap;

    internal static string GetOrigin(IConfiguration configuration)
        => CowlookOptionsValidator.PublicUrl(configuration).GetLeftPart(UriPartial.Authority);

    internal static bool SameOrigin(HttpRequest request, string origin, string destination)
    {
        var headers = request.Headers;
        var hasSite = headers.TryGetValue("Sec-Fetch-Site", out var site);
        var hasOrigin = headers.TryGetValue("Origin", out var suppliedOrigin);
        return (hasSite || hasOrigin)
            && (!hasSite || site.ToString() == "same-origin")
            && (!hasOrigin || string.Equals(suppliedOrigin.ToString(), origin, StringComparison.OrdinalIgnoreCase))
            && (!headers.TryGetValue("Sec-Fetch-Dest", out var dest) || dest.ToString() == destination);
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var request = http.Request;
        var client = request.Headers["Cowlook-Client"];
        if (client.Count != 1 || string.IsNullOrWhiteSpace(client[0]) || !SameOrigin(request, _origin, "empty"))
        {
            return ApiProblem.Create(403, "csrf-rejected");
        }

        if (request.Cookies[SessionCookie.Name] is not { } secret || repository.FindSession(secret) is not { } session)
        {
            return ApiProblem.Create(401, "unauthenticated");
        }

        var principal = request.Headers["Cowlook-Principal"];
        var bootstrap = http.GetEndpoint()?.Metadata.GetMetadata<Bootstrap>() is not null;
        if ((!bootstrap || principal.Count > 0)
            && (principal.Count != 1 || principal[0] != session.PrincipalId.ToString("D")))
        {
            return ApiProblem.Create(409, "principal-changed");
        }

        if (!HttpMethods.IsGet(request.Method) &&
            (request.ContentType is not null || http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true)
            && !request.HasJsonContentType())
        {
            return ApiProblem.Create(415, "unsupported-media-type");
        }

        SessionCookie.SetSession(http, session);
        return await next(context);
    }
}
