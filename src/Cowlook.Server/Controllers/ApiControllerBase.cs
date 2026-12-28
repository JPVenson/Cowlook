using System.Diagnostics.CodeAnalysis;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;

namespace Cowlook.Server.Controllers;

/// <summary>
/// Base of every controller of the unified API. It brings the request filter, the rate limit of reads, the error
/// mapping and automatic model validation, so an action only binds, calls one service and names its problems.
/// An action that writes says so with the policy <see cref="RateLimits.Write"/>.
/// </summary>
[ApiController, ApiEndpoint]
[EnableRateLimiting(RateLimits.Read)]
[TypeFilter<ApiExceptionFilter>]
public abstract class ApiControllerBase : ControllerBase
{
    private protected SessionDto CurrentSession => SessionCookie.FindSession(HttpContext)
        ?? throw new InvalidOperationException("The endpoint does not require a session.");

    private protected PrincipalScope Scope => CurrentSession.Scope;

    /// <summary>For the audit log.</summary>
    private protected ClientInfo Client => RequestClient.Of(HttpContext);

    private protected Problem CreateProblem(string code) => ApiProblems.Create(HttpContext, code);

    /// <summary>Reads the header <c>If-Match</c> of a write that needs it.</summary>
    /// <param name="etag">One version, or <c>*</c> for any.</param>
    private protected bool TryReadIfMatch([NotNullWhen(true)] out string? etag, [NotNullWhen(false)] out ObjectResult? problem)
    {
        (etag, problem) = (null, null);
        if (!Request.Headers.TryGetValue(HeaderNames.IfMatch, out var header))
        {
            problem = CreateProblem(ProblemCodes.PreconditionRequired).ToResult();
            return false;
        }

        if (!EntityTagHeaderValue.TryParseStrictList(header, out var tags) || tags.Count != 1)
        {
            problem = CreateProblem(ProblemCodes.BadRequest).ToResult();
            return false;
        }

        etag = tags[0].ToString();
        return true;
    }
}
