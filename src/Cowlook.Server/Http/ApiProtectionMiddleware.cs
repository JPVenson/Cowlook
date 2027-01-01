using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Sync;
using Microsoft.AspNetCore.Http.Features;

namespace Cowlook.Server.Http;

/// <summary>
/// The request filter of D-49 and D-88. It runs before the rate limiter, which counts per principal, and before
/// model binding, so a caller it refuses uses up nothing and learns nothing about the endpoint.
/// </summary>
internal sealed class ApiProtectionMiddleware(RequestDelegate next, SecurityOptions security)
{
    public async Task InvokeAsync(HttpContext http, ISessionService sessions, IMailboxEngine engine, PublicAddress address)
    {
        var endpoint = http.GetEndpoint();
        if (endpoint?.Metadata.GetMetadata<ApiEndpointAttribute>() is not null
            && await FindProblemAsync(http, endpoint, sessions, address) is { } problem)
        {
            await ApiProblems.WriteAsync(http, problem);
            return;
        }

        if (endpoint?.Metadata.GetMetadata<ContentEndpointAttribute>() is not null)
        {
            // Another site must not be able to embed or probe what belongs to somebody (architecture/10, section 4.3).
            if (http.Request.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site != "same-origin" && site != "none")
            {
                http.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if ((await SessionCookie.AuthenticateAsync(http, security, sessions)).Session is null)
            {
                http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
        }

        if (SessionCookie.FindSession(http) is { } session)
        {
            engine.NotePresence(session.Scope);
        }

        await next(http);
    }

    private async Task<Problem?> FindProblemAsync(HttpContext http, Endpoint endpoint, ISessionService sessions, PublicAddress address)
    {
        var client = http.Request.Headers[ApiHeaders.Client];
        if (client.Count != 1 || string.IsNullOrWhiteSpace(client[0])
            || !RequestOrigin.IsSameOrigin(http.Request, address, destination: "empty"))
        {
            return ApiProblems.Create(http, ProblemCodes.CsrfRejected);
        }

        var use = endpoint.Metadata.GetMetadata<SessionUseAttribute>()?.Use ?? SessionUse.Principal;
        var (session, reason) = await SessionCookie.AuthenticateAsync(http, security, sessions);
        if (session is null && use != SessionUse.Optional)
        {
            return ApiProblems.Create(http, ProblemCodes.Unauthenticated) with { Reason = reason };
        }

        var principal = http.Request.Headers[ApiHeaders.Principal];
        if (session is not null && (use == SessionUse.Principal || principal.Count > 0)
            && (principal.Count != 1 || principal[0] != session.PrincipalId.Value.ToString("D")))
        {
            return ApiProblems.Create(http, ProblemCodes.PrincipalChanged);
        }

        return !HttpMethods.IsGet(http.Request.Method) && HasBody(http) && !http.Request.HasJsonContentType()
            && endpoint.Metadata.GetMetadata<AcceptsFileAttribute>() is null
            ? ApiProblems.Create(http, ProblemCodes.UnsupportedMediaType)
            : null;
    }

    private static bool HasBody(HttpContext http) => http.Request.ContentType is not null
        || http.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true;
}
