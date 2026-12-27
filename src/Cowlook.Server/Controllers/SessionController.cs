using Cowlook.Contracts;
using Cowlook.Server.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class SessionController(IBootstrapService bootstrap, ISessionService sessions, HostingOptions hosting)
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

    [HttpPost(Routes.EndAllSessions), EnableRateLimiting(RateLimits.Write)]
    public async Task<SignOutResponse> SignOutEverywhereAsync(CancellationToken cancellationToken)
    {
        await sessions.SignOutEverywhereAsync(Scope, cancellationToken);
        return ForgetBrowser();
    }

    private SignOutResponse ForgetBrowser()
    {
        SessionCookie.Delete(HttpContext, hosting);
        Response.Headers["Clear-Site-Data"] = "\"cache\", \"storage\"";
        return new("/" + Routes.Login);
    }
}
