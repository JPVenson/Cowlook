using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts)]
public sealed class AccountsController(IAccountService accounts, IAccountLinkService links) : ApiControllerBase
{
    [HttpGet]
    public async Task<AccountListResponse> ListAsync(CancellationToken cancellationToken) =>
        new(await accounts.ListAsync(Scope, cancellationToken));

    /// <summary>Mail servers of which accounts can be added. The operator decides about them.</summary>
    [HttpGet("/" + Routes.ApiPrefix + "/" + Routes.BackEnds)]
    public LinkableServerList ListServers() => new(links.ListServers());

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.AlreadyExists, ProblemCodes.LimitExceeded, ProblemCodes.CredentialsRefused, ProblemCodes.SenderNotGranted, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<AccountListResponse> LinkAsync([FromBody] AccountLinkRequest request, CancellationToken cancellationToken)
    {
        await links.LinkAsync(Scope, request, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    [HttpPost("{accountId:guid}/" + Routes.AccountPassword), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Connect), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.CredentialsRefused, ProblemCodes.SenderNotGranted, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<AccountListResponse> SetPasswordAsync(Guid accountId, [FromBody] AccountPasswordRequest request, CancellationToken cancellationToken)
    {
        await links.SetPasswordAsync(Scope, accountId, request.Password, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    [HttpDelete("{accountId:guid}"), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.PolicyViolation)]
    public async Task<AccountListResponse> UnlinkAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await links.UnlinkAsync(Scope, accountId, cancellationToken);
        return await ListAsync(cancellationToken);
    }

    [HttpGet("{accountId:guid}/" + Routes.AccountStorage), Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MailboxStorage> GetStorageAsync(Guid accountId, CancellationToken cancellationToken) => accounts.GetStorageAsync(Scope, accountId, cancellationToken);

    [HttpPost("{accountId:guid}/" + Routes.AccountSync), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> SynchroniseAsync(Guid accountId, CancellationToken cancellationToken)
    {
        await accounts.SynchroniseAsync(Scope, accountId, cancellationToken);
        return NoContent();
    }
}
