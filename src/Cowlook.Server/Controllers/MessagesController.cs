using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix)]
public sealed class MessagesController(
    IMessageListService messages, IMessageActionService actions, IMessageContentService contents, IReceiptService receipts, IContactImportService people) : ApiControllerBase
{
    [HttpPost(Routes.MessageWindow), RequestSizeLimit(32 * 1024)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<MessageWindow> QueryAsync([FromBody] MessageQuery query, CancellationToken cancellationToken) =>
        messages.QueryAsync(Scope, query, cancellationToken);

    /// <summary>How many messages several lists have, for the numbers beside search folders.</summary>
    [HttpPost(Routes.MessageCount), RequestSizeLimit(512 * 1024)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<MessageCounts> CountAsync([FromBody] MessageCountRequest request, CancellationToken cancellationToken) => messages.CountAsync(Scope, request, cancellationToken);

    [HttpPost(Routes.MessageList), RequestSizeLimit(32 * 1024)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<MessageListResponse> ListAsync([FromBody] MessageIdList request, CancellationToken cancellationToken) =>
        new(await messages.ListAsync(Scope, request.Ids, cancellationToken));

    [HttpGet(Routes.Messages + "/{messageId:guid}"), Problems(ProblemCodes.NotFound)]
    public async Task<ActionResult<MessageDetail>> GetAsync(Guid messageId, CancellationToken cancellationToken) =>
        await messages.FindAsync(Scope, messageId, cancellationToken) is { } message ? message : CreateProblem(ProblemCodes.NotFound).ToResult();

    /// <param name="remote">Show pictures from the Internet this time.</param>
    /// <param name="text">Show plain text whatever the sender chose.</param>
    [HttpGet(Routes.Messages + "/{messageId:guid}/" + Routes.MessageBody)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MessageBody> GetBodyAsync(Guid messageId, [FromQuery] bool remote, [FromQuery] bool text, CancellationToken cancellationToken) =>
        contents.GetBodyAsync(Scope, messageId, remote, text, cancellationToken);

    /// <summary>Leaves a mailing list whose messages promise that one request is enough.</summary>
    [HttpPost(Routes.Messages + "/{messageId:guid}/" + Routes.MessageUnsubscribe), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<IActionResult> UnsubscribeAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await contents.UnsubscribeAsync(Scope, messageId, cancellationToken);
        return NoContent();
    }

    /// <summary>Sends the receipt somebody has asked for, or keeps the message from asking again.</summary>
    [HttpPost(Routes.Messages + "/{messageId:guid}/" + Routes.MessageReceipt), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.AccessEnded, ProblemCodes.SenderDenied, ProblemCodes.RecipientRefused, ProblemCodes.MessageRefused, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<IActionResult> AnswerReceiptAsync(Guid messageId, [FromBody] ReceiptAnswer answer, CancellationToken cancellationToken)
    {
        await receipts.AnswerAsync(Scope, messageId, answer, cancellationToken);
        return NoContent();
    }

    /// <summary>The header of a message and what the mail server says about its sender.</summary>
    [HttpGet(Routes.Messages + "/{messageId:guid}/" + Routes.MessageHeaders), Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MessageHeaders> GetHeadersAsync(Guid messageId, CancellationToken cancellationToken) => contents.GetHeadersAsync(Scope, messageId, cancellationToken);

    /// <summary>The beginning of an attached text file.</summary>
    [HttpGet(Routes.Messages + "/{messageId:guid}/parts/{partId}/" + Routes.AttachmentText)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedMediaType, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<AttachmentText> GetAttachmentTextAsync(Guid messageId, string partId, CancellationToken cancellationToken) => contents.GetTextAsync(Scope, messageId, partId, cancellationToken);

    /// <summary>The contacts of an attached file, to be looked at before somebody adds them.</summary>
    [HttpGet(Routes.Messages + "/{messageId:guid}/parts/{partId}/" + Routes.AttachedContacts)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.NoContacts, ProblemCodes.LimitExceeded, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<AttachedContacts> GetAttachedContactsAsync(Guid messageId, string partId, CancellationToken cancellationToken) => people.PreviewAsync(Scope, messageId, partId, cancellationToken);

    /// <summary>A message that is attached to another one, as something to read.</summary>
    /// <param name="partId">Of an attachment whose <c>isMessage</c> is true.</param>
    /// <param name="remote">Show pictures from the Internet this time.</param>
    [HttpGet(Routes.Messages + "/{messageId:guid}/parts/{partId}/" + Routes.AttachedMessage)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<AttachedMessage> GetAttachedMessageAsync(Guid messageId, string partId, [FromQuery] bool remote, CancellationToken cancellationToken) =>
        contents.GetAttachedAsync(Scope, messageId, partId, remote, cancellationToken);

    [HttpGet(Routes.Threads + "/{threadId:guid}"), Problems(ProblemCodes.NotFound)]
    public async Task<ActionResult<ThreadResponse>> GetThreadAsync(Guid threadId, CancellationToken cancellationToken) =>
        await messages.FindThreadAsync(Scope, threadId, cancellationToken) is { } thread ? thread : CreateProblem(ProblemCodes.NotFound).ToResult();

    [HttpPost(Routes.MessageBatch), RequestSizeLimit(64 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.UnsupportedByAccount, ProblemCodes.LimitExceeded, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<MessageBatchResponse> ApplyAsync([FromBody] MessageBatchRequest request, CancellationToken cancellationToken) =>
        actions.ApplyAsync(Scope, request, cancellationToken);
}
