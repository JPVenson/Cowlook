using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Accounts + "/{accountId:guid}/" + Routes.Quarantine)]
[Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.AccessEnded, ProblemCodes.ProviderUnreachable)]
public sealed class QuarantineController(IQuarantineService quarantine) : ApiControllerBase
{
    [HttpGet]
    public Task<QuarantineList> ListAsync(Guid accountId, CancellationToken cancellationToken) => quarantine.ListAsync(Scope, accountId, cancellationToken);

    [HttpGet("{itemId:int}/" + Routes.QuarantinePreview)]
    public Task<QuarantinePreview> PreviewAsync(Guid accountId, int itemId, CancellationToken cancellationToken) => quarantine.PreviewAsync(Scope, accountId, itemId, cancellationToken);

    [HttpPost("{itemId:int}/" + Routes.QuarantineRelease), EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> ReleaseAsync(Guid accountId, int itemId, CancellationToken cancellationToken)
    {
        await quarantine.ReleaseAsync(Scope, accountId, itemId, cancellationToken);
        return NoContent();
    }

    [HttpDelete("{itemId:int}"), EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> DeleteAsync(Guid accountId, int itemId, CancellationToken cancellationToken)
    {
        await quarantine.DeleteAsync(Scope, accountId, itemId, cancellationToken);
        return NoContent();
    }
}
