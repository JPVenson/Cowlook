using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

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

    private protected Problem CreateProblem(string code) => ApiProblems.Create(HttpContext, code);
}
