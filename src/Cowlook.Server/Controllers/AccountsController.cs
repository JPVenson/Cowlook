using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts)]
public sealed class AccountsController(IAccountService accounts) : ApiControllerBase
{
    [HttpGet]
    public async Task<AccountListResponse> ListAsync(CancellationToken cancellationToken) =>
        new(await accounts.ListAsync(Scope, cancellationToken));

    [HttpGet("{accountId:guid}/" + Routes.AccountStorage), Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken) => accounts.GetStorageAsync(Scope, accountId, cancellationToken);

    [HttpPost("{accountId:guid}/" + Routes.AccountSync), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> SynchroniseAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await accounts.SynchroniseAsync(Scope, accountId, cancellationToken);
        return NoContent();
    }
}
