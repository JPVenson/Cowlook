using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix), DevelopmentOnly]
[Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
    ProblemCodes.UnsupportedMediaType)]
public sealed class DevelopmentMessagesController(IDevelopmentMailboxService mailbox) : ApiControllerBase
{
    [HttpPost(Routes.DevelopmentMessages), RequestSizeLimit(8 * 1024)]
    public Task<DemoWindow> QueryAsync([FromBody] DemoQuery query, CancellationToken cancellationToken) =>
        mailbox.QueryAsync(Scope, query, cancellationToken);

    [HttpPost(Routes.DevelopmentMessageActions), RequestSizeLimit(16 * 1024), EnableRateLimiting(RateLimits.Write)]
    public Task<DemoMessageActionResult> ApplyAsync([FromBody] DemoMessageAction action, CancellationToken cancellationToken) =>
        mailbox.ApplyAsync(Scope, action, cancellationToken);

    [HttpPost(Routes.DevelopmentUndo), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    public Task<DemoMessageActionResult> UndoAsync([FromBody] DemoUndoAction action, CancellationToken cancellationToken) =>
        mailbox.UndoAsync(Scope, action, cancellationToken);
}
