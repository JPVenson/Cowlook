using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Folders)]
public sealed class FoldersController(IFolderService folders) : ApiControllerBase
{
    /// <param name="accountIds">Repeat <c>accountId</c> to select accounts. Omit it for all of them.</param>
    [HttpGet, Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound)]
    public async Task<FolderListResponse> ListAsync(
        [FromQuery(Name = "accountId")] Guid[] accountIds, CancellationToken cancellationToken) =>
        new(await folders.ListAsync(Scope, [.. accountIds.Select(id => new AccountId(id))], cancellationToken));
}
