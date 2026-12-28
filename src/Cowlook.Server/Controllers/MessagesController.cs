using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class MessagesController(IMessageListService messages, IMessageActionService actions) : ApiControllerBase
{
    [HttpPost(Routes.MessageWindow), RequestSizeLimit(32 * 1024)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<MessageWindow> QueryAsync([FromBody] MessageQuery query, CancellationToken cancellationToken) =>
        messages.QueryAsync(Scope, query, cancellationToken);

    [HttpPost(Routes.MessageList), RequestSizeLimit(32 * 1024)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<MessageListResponse> ListAsync([FromBody] MessageIdList request, CancellationToken cancellationToken) =>
        new(await messages.ListAsync(Scope, request.Ids, cancellationToken));

    [HttpGet(Routes.Messages + "/{messageId:guid}"), Problems(ProblemCodes.NotFound)]
    public async Task<ActionResult<MessageDetail>> GetAsync(Guid messageId, CancellationToken cancellationToken) =>
        await messages.FindAsync(Scope, messageId, cancellationToken) is { } message ? message : CreateProblem(ProblemCodes.NotFound).ToResult();

    [HttpGet(Routes.Threads + "/{threadId:guid}"), Problems(ProblemCodes.NotFound)]
    public async Task<ActionResult<ThreadResponse>> GetThreadAsync(Guid threadId, CancellationToken cancellationToken) =>
        await messages.FindThreadAsync(Scope, threadId, cancellationToken) is { } thread ? thread : CreateProblem(ProblemCodes.NotFound).ToResult();

    [HttpPost(Routes.MessageBatch), RequestSizeLimit(64 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MessageBatchResponse> ApplyAsync([FromBody] MessageBatchRequest request, CancellationToken cancellationToken) =>
        actions.ApplyAsync(Scope, request, cancellationToken);
}
