using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

/// <summary>
/// Base of every controller of the unified API. It brings the request filter, the error mapping and automatic
/// model validation, so a controller only binds, calls one service and chooses the status.
/// </summary>
[ApiController]
[ServiceFilter<ApiRequestFilter>]
[TypeFilter<ApiExceptionFilter>]
public abstract class ApiControllerBase : ControllerBase
{
    private protected SessionDto CurrentSession => SessionCookie.GetSession(HttpContext);

    private protected PrincipalScope Scope => CurrentSession.Scope;

    private protected static ObjectResult Problem(
        int status, string code, IReadOnlyList<FieldError>? errors = null, string? currentEtag = null) =>
        ApiProblems.Result(status, code, errors, currentEtag);
}
