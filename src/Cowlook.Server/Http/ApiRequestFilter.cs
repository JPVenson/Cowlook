using Cowlook.Contracts;
using Cowlook.Server.Configuration;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Cowlook.Server.Http;

/// <summary>
/// The request filter of D-49 and D-88. It is an authorisation filter, so a request it refuses is neither
/// bound nor validated and learns nothing about the endpoint.
/// </summary>
internal sealed class ApiRequestFilter(ISessionService sessions, HostingOptions hosting) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var client = http.Request.Headers[ApiHeaders.Client];
        if (client.Count != 1 || string.IsNullOrWhiteSpace(client[0])
            || !RequestOrigin.IsSameOrigin(http.Request, hosting, destination: "empty"))
        {
            context.Result = ApiProblems.Result(StatusCodes.Status403Forbidden, ProblemCodes.CsrfRejected);
            return;
        }

        if (await SessionCookie.AuthenticateAsync(http, sessions) is not { } session)
        {
            context.Result = ApiProblems.Result(StatusCodes.Status401Unauthorized, ProblemCodes.Unauthenticated);
            return;
        }

        var principal = http.Request.Headers[ApiHeaders.Principal];
        var isOptional = context.ActionDescriptor.EndpointMetadata.OfType<OmitsPrincipalAttribute>().Any();
        if (!(isOptional && principal.Count == 0)
            && (principal.Count != 1 || principal[0] != session.PrincipalId.Value.ToString("D")))
        {
            context.Result = ApiProblems.Result(StatusCodes.Status409Conflict, ProblemCodes.PrincipalChanged);
            return;
        }

        if (!HttpMethods.IsGet(http.Request.Method) && HasBody(http) && !http.Request.HasJsonContentType())
        {
            context.Result = ApiProblems.Result(StatusCodes.Status415UnsupportedMediaType, ProblemCodes.UnsupportedMediaType);
        }
    }

    private static bool HasBody(HttpContext http) => http.Request.ContentType is not null
        || http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;
}
