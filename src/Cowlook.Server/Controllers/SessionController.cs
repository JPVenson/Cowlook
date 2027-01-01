using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class SessionController(IBootstrapService bootstrap, ISessionService sessions, SecurityOptions security)
    : ApiControllerBase
{
    [HttpGet(Routes.Bootstrap), SessionUse(SessionUse.Session)]
    public Task<BootstrapResponse> GetBootstrapAsync(CancellationToken cancellationToken) =>
        bootstrap.GetAsync(CurrentSession, cancellationToken);

    [HttpGet(Routes.Session)]
    public Task<SessionResponse> GetSessionAsync(CancellationToken cancellationToken) =>
        bootstrap.GetSessionAsync(CurrentSession, cancellationToken);

    [HttpPost(Routes.SignOut), EnableRateLimiting(RateLimits.Write)]
    public async Task<SignOutResponse> SignOutAsync(CancellationToken cancellationToken)
    {
        await sessions.SignOutAsync(CurrentSession, cancellationToken);
        return ForgetBrowser();
    }

    [HttpGet(Routes.Sessions)]
    public Task<SessionList> ListAsync(CancellationToken cancellationToken) => sessions.ListAsync(CurrentSession, cancellationToken);

    [HttpDelete(Routes.Sessions + "/{sessionId:guid}"), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> EndAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        await sessions.EndAsync(Scope, sessionId, cancellationToken);
        return NoContent();
    }

    [HttpPost(Routes.EndAllSessions), EnableRateLimiting(RateLimits.Write)]
    public async Task<SignOutResponse> SignOutEverywhereAsync(CancellationToken cancellationToken)
    {
        await sessions.SignOutEverywhereAsync(Scope, cancellationToken);
        return ForgetBrowser();
    }

    private SignOutResponse ForgetBrowser()
    {
        SessionCookie.Delete(HttpContext, security);
        Response.Headers["Clear-Site-Data"] = "\"cache\", \"storage\"";
        return new($"/{Routes.SignedOut}?reason={SignInReasons.SignedOut}");
    }
}
