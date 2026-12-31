using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.TrustedSenders)]
public sealed class TrustedSendersController(ITrustedSenderService senders) : ApiControllerBase
{
    [HttpGet]
    public async Task<TrustedSenderList> ListAsync(CancellationToken cancellationToken) => new(await senders.ListAsync(Scope, cancellationToken));

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<TrustedSenderList> AddAsync([FromBody] TrustedSenderRequest request, CancellationToken cancellationToken)
    {
        await senders.AddAsync(Scope, request.Address, cancellationToken);
        return new(await senders.ListAsync(Scope, cancellationToken));
    }

    [HttpDelete("{address}"), EnableRateLimiting(RateLimits.Write)]
    public async Task<TrustedSenderList> RemoveAsync(string address, CancellationToken cancellationToken)
    {
        await senders.RemoveAsync(Scope, address, cancellationToken);
        return new(await senders.ListAsync(Scope, cancellationToken));
    }

    [HttpDelete, EnableRateLimiting(RateLimits.Write)]
    public async Task<IActionResult> RemoveAllAsync(CancellationToken cancellationToken)
    {
        await senders.RemoveAllAsync(Scope, cancellationToken);
        return NoContent();
    }
}
