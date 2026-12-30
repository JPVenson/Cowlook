using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Mail that comes from a mailbox somewhere else. Every change answers with everything.</summary>
[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.MailFetches)]
[Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable)]
public sealed class MailFetchesController(IMailFetchService fetches) : ApiControllerBase
{
    [HttpGet]
    public Task<MailFetchList> ListAsync(Guid accountId, CancellationToken cancellationToken) => fetches.ListAsync(Scope, accountId, cancellationToken);

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.AlreadyExists)]
    public Task<MailFetchList> AddAsync(Guid accountId, [FromBody] MailFetchRequest request, CancellationToken cancellationToken) => fetches.AddAsync(Scope, accountId, request, cancellationToken);

    [HttpPatch("{fetchId:int}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public Task<MailFetchList> ChangeAsync(Guid accountId, int fetchId, [FromBody] MailFetchPatch patch, CancellationToken cancellationToken) =>
        fetches.ChangeAsync(Scope, accountId, fetchId, patch, cancellationToken);

    [HttpDelete("{fetchId:int}"), EnableRateLimiting(RateLimits.Write)]
    public Task<MailFetchList> DeleteAsync(Guid accountId, int fetchId, CancellationToken cancellationToken) => fetches.DeleteAsync(Scope, accountId, fetchId, cancellationToken);
}
