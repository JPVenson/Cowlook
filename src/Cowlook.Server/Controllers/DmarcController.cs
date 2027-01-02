using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Dmarc;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>What others report about mail in the name of a domain, out of the messages in a mailbox.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.Dmarc), Problems(ProblemCodes.NotFound)]
public sealed class DmarcController(IDmarcService dmarc) : ApiControllerBase
{
    /// <param name="accountId">The mailbox.</param>
    /// <param name="domain">Null for the domain with most mail.</param>
    /// <param name="days">How far to look back.</param>
    /// <param name="cancellationToken">Ends the question.</param>
    [HttpGet]
    public Task<DmarcOverview> GetAsync(Guid accountId, [FromQuery, StringLength(253)] string? domain = null, [FromQuery, Range(1, 365)] int days = 30, CancellationToken cancellationToken = default) =>
        dmarc.GetAsync(Scope, accountId, domain, days, cancellationToken);

    [HttpPut, RequestSizeLimit(4 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.ValidationFailed)]
    public Task<DmarcOverview> SetUpAsync(Guid accountId, [FromBody] DmarcSetupRequest request, CancellationToken cancellationToken) => dmarc.SetUpAsync(Scope, accountId, request, cancellationToken);

    [HttpDelete, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> EndAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await dmarc.EndAsync(Scope, accountId, cancellationToken);
        return NoContent();
    }
}
