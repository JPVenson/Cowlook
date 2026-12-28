using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.People)]
public sealed class PeopleController(IPeopleService people) : ApiControllerBase
{
    /// <param name="q">The beginning of a name or an address.</param>
    [HttpGet, Problems(ProblemCodes.ValidationFailed)]
    public async Task<PeopleList> FindAsync([FromQuery] string q, CancellationToken cancellationToken) => new(await people.FindAsync(Scope, q, cancellationToken));

    /// <summary>Takes somebody out of the suggestions.</summary>
    [HttpDelete("{address}"), EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> ForgetAsync(string address, CancellationToken cancellationToken)
    {
        await people.ForgetAsync(Scope, address, cancellationToken);
        return NoContent();
    }
}
