using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Outbox)]
public sealed class OutboxController(IOutboxService outbox) : ApiControllerBase
{
    /// <summary>What is on its way, what waits for a decision, and what has ended within a day.</summary>
    [HttpGet]
    public async Task<OutboxList> ListAsync(CancellationToken cancellationToken) => new(await outbox.ListAsync(Scope, cancellationToken));

    /// <summary>Stops a message that has not begun to leave.</summary>
    [HttpPost("{operationId:guid}/" + Routes.OutboxCancel), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound, ProblemCodes.TooLate)]
    public Task<OutboxItem> CancelAsync(Guid operationId, CancellationToken cancellationToken) => outbox.CancelAsync(Scope, operationId, cancellationToken);

    /// <summary>Lets a message leave at another time, or now.</summary>
    [HttpPost("{operationId:guid}/" + Routes.OutboxReschedule), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.TooLate, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<OutboxItem> RescheduleAsync(Guid operationId, [FromBody] OutboxReschedule request, CancellationToken cancellationToken) =>
        outbox.RescheduleAsync(Scope, operationId, request.SendAt, cancellationToken);

    /// <summary>Tries once more to put a message that has left into the Sent folder.</summary>
    [HttpPost("{operationId:guid}/" + Routes.OutboxStoreCopy), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<OutboxItem> StoreSentCopyAsync(Guid operationId, CancellationToken cancellationToken) => outbox.StoreSentCopyAsync(Scope, operationId, cancellationToken);

    /// <summary>Decides about a message whose fate nobody knows, because the connection broke while it left.</summary>
    [HttpPost("{operationId:guid}/" + Routes.OutboxResolve), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.TooLate, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<OutboxItem> ResolveAsync(Guid operationId, [FromBody] OutboxDecision decision, CancellationToken cancellationToken) =>
        outbox.ResolveAsync(Scope, operationId, decision.Decision, cancellationToken);
}
