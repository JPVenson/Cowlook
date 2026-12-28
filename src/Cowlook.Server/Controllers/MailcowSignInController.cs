using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Configuration;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>
/// The way to mailcow and back. Not part of the unified API: the browser navigates here, and the single-use state protects
/// the answer instead of the request filter (D-69).
/// </summary>
[Route("auth/oauth/{backEndId}"), EnableRateLimiting(RateLimits.SignIn)]
public sealed class MailcowSignInController(IMailcowSignInService signIn, BackEndOptions backEnd, SecurityOptions security) : ControllerBase
{
    [HttpGet("start")]
    public async Task<IActionResult> StartAsync(string backEndId, string? returnPath, string? sharedComputer, CancellationToken cancellationToken)
    {
        if (backEndId != backEnd.Id)
        {
            return NotFound();
        }

        var started = await signIn.StartAsync(returnPath, sharedComputer is "on" or "true",
            CorrelationCookie.Read(HttpContext, security), cancellationToken);
        CorrelationCookie.Append(HttpContext, security, started.Correlation);
        return Redirect(started.Address.AbsoluteUri);
    }

    [HttpGet("callback")]
    public async Task<IActionResult> CompleteAsync(string backEndId, string? state, string? code, CancellationToken cancellationToken)
    {
        if (backEndId != backEnd.Id)
        {
            return NotFound();
        }

        var correlation = CorrelationCookie.Read(HttpContext, security);
        CorrelationCookie.Delete(HttpContext, security);
        try
        {
            var completed = await signIn.CompleteAsync(state, code, correlation, ClientOf(HttpContext), cancellationToken);
            SessionCookie.Append(HttpContext, security, completed.Session);
            Response.Headers.Location = completed.ReturnPath;
        }
        catch (SignInRefusedException refused)
        {
            Response.Headers.Location = $"/{Routes.SignedOut}?reason={refused.Reason}";
        }

        return StatusCode(StatusCodes.Status303SeeOther);
    }

    private static ClientInfo ClientOf(HttpContext http)
    {
        var userAgent = http.Request.Headers.UserAgent.ToString();
        return new(http.Connection.RemoteIpAddress?.ToString(), userAgent.Length > 256 ? userAgent[..256] : userAgent);
    }
}
