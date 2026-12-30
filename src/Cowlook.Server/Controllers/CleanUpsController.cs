using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>What the server clears away once a day. Every change answers with the whole list.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.CleanUps), Problems(ProblemCodes.NotFound)]
public sealed class CleanUpsController(ICleanUpService cleanUps) : ApiControllerBase
{
    [HttpGet]
    public Task<CleanUpList> ListAsync(Guid accountId, CancellationToken cancellationToken) => cleanUps.ListAsync(Scope, accountId, cancellationToken);

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.LimitExceeded, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<CleanUpList> AddAsync(Guid accountId, [FromBody] CleanUpRequest request, CancellationToken cancellationToken) => cleanUps.AddAsync(Scope, accountId, request, cancellationToken);

    [HttpDelete("{cleanUpId:guid}"), EnableRateLimiting(RateLimits.Write)]
    public Task<CleanUpList> DeleteAsync(Guid accountId, Guid cleanUpId, CancellationToken cancellationToken) => cleanUps.DeleteAsync(Scope, accountId, cleanUpId, cancellationToken);
}
