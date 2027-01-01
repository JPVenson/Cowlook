using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

/// <summary>Target of the form on the login page in Development. Not part of the unified API.</summary>
[ApiController, Route("auth/dev-sign-in"), DevelopmentOnly]
public sealed class DevelopmentSignInController(IDevelopmentSignInService signIn, SecurityOptions security) : ControllerBase
{
    // The size limit has order 900. The filter reads the form, so it has to come later.
    [HttpPost, RequestSizeLimit(8 * 1024), ServiceFilter<SignInFormFilter>(Order = 1000)]
    public async Task<IActionResult> SignInAsync(
        [FromForm] string? address, [FromForm] string? password, [FromForm] string? sharedComputer, CancellationToken cancellationToken)
    {
        try
        {
            // A ticked box without a value arrives as "on".
            var created = await signIn.SignInAsync(address?.Trim().ToLowerInvariant() ?? "", password ?? "",
                new("development", sharedComputer is "on" or "true", RequestClient.Of(HttpContext)), cancellationToken);
            if (created is null)
            {
                return Redirect($"/{Routes.SignedOut}?reason={SignInReasons.WrongCredentials}");
            }

            SessionCookie.Append(HttpContext, security, created);
            return Redirect("/");
        }
        catch (BackEndUnavailableException)
        {
            return Redirect($"/{Routes.SignedOut}?reason={SignInReasons.TemporarilyUnavailable}");
        }
    }
}
