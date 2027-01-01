using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>
/// The way back from a provider where somebody has let cowlook into a mailbox. Not part of the unified API: the browser navigates here,
/// and the single-use state protects the answer together with the session (D-69). Without a valid state nobody is asked anything.
/// </summary>
[Route("auth/link/{backEndId}"), EnableRateLimiting(RateLimits.Write), ApiExplorerSettings(IgnoreApi = true)]
public sealed class AccountLinkController(IAccountAuthorizationService authorizations, ISessionService sessions, SecurityOptions security, PublicAddress address) : ControllerBase
{
    [HttpGet("callback")]
    public async Task<IActionResult> CompleteAsync(string backEndId, string? state, string? code, string? error, CancellationToken cancellationToken)
    {
        if (this.SendOn(state, address) is { } sentOn)
        {
            return sentOn;
        }

        var correlation = CorrelationCookie.Read(HttpContext, security, CorrelationCookie.ForLinking);
        CorrelationCookie.Delete(HttpContext, security, CorrelationCookie.ForLinking);
        if ((await SessionCookie.AuthenticateAsync(HttpContext, security, sessions)).Session is not { } session)
        {
            // Whoever is not signed in here cannot add anything.
            Response.Headers.Location = $"/{Routes.Login}";
            return StatusCode(StatusCodes.Status303SeeOther);
        }

        var result = AccountLinkResults.Done;
        try
        {
            await authorizations.CompleteAsync(session.Scope, backEndId, state, code, error, correlation, cancellationToken);
        }
        catch (RequestRefusedException refused)
        {
            result = refused.Code;
        }
        catch (BackEndUnavailableException)
        {
            result = ProblemCodes.ProviderUnreachable;
        }

        // Without the code in the address, and so that going back in the browser does not repeat it.
        Response.Headers.Location = $"/mail?{AccountLinkResults.Parameter}={result}";
        return StatusCode(StatusCodes.Status303SeeOther);
    }
}
