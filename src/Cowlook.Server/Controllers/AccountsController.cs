using Cowlook.Contracts;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts)]
public sealed class AccountsController(IAccountService accounts) : ApiControllerBase
{
    [HttpGet]
    public async Task<AccountListResponse> ListAsync(CancellationToken cancellationToken) =>
        new(await accounts.ListAsync(Scope, cancellationToken));
}
