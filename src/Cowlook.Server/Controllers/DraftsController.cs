using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Drafts)]
public sealed class DraftsController(IDraftService drafts, IOutboxService outbox, IRemoteImageService remoteImages) : ApiControllerBase
{
    /// <param name="onlyHere">Those the mailbox has no copy of, although it should have one by now.</param>
    [HttpGet]
    public async Task<DraftList> ListAsync([FromQuery] bool onlyHere, CancellationToken cancellationToken) => new(await drafts.ListAsync(Scope, onlyHere, cancellationToken));

    /// <summary>Starts a message: empty, as an answer, from one in the Drafts folder, or to suggest another time for a meeting.</summary>
    [HttpPost, RequestSizeLimit(64 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.PermissionDenied, ProblemCodes.RecurrenceUnsupported, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<Draft> CreateAsync([FromBody] DraftSeed seed, CancellationToken cancellationToken) => drafts.CreateAsync(Scope, seed, cancellationToken);

    [HttpGet("{draftId:guid}"), Problems(ProblemCodes.NotFound)]
    public Task<Draft> GetAsync(Guid draftId, CancellationToken cancellationToken) => drafts.GetAsync(Scope, draftId, cancellationToken);

    [HttpPut("{draftId:guid}"), AcceptsIfMatch, RequestSizeLimit(5 * 1024 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.StateMismatch, ProblemCodes.DraftLocked,
        ProblemCodes.TextRefused, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<ActionResult<Draft>> SaveAsync(Guid draftId, [FromBody] DraftContent content, CancellationToken cancellationToken) =>
        await drafts.SaveAsync(Scope, draftId, content, Request.Headers.IfMatch is [{ Length: > 0 } etag] ? etag : null, cancellationToken) is { } draft
            ? draft
            : (CreateProblem(ProblemCodes.StateMismatch) with { CurrentEtag = (await drafts.GetAsync(Scope, draftId, cancellationToken)).Etag }).ToResult();

    /// <summary>Says what would be sent of a text somebody has written as HTML, and what would be left out.</summary>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.TextClean), RequestSizeLimit(5 * 1024 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.TextRefused)]
    public Task<CleanedText> CleanAsync([FromBody] TextCleanRequest request, CancellationToken cancellationToken) => drafts.CleanAsync(Scope, request, cancellationToken);

    /// <summary>Lets the editor show pictures from the Internet in what somebody writes. They come through cowlook.</summary>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.TextPictures), RequestSizeLimit(512 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    public TextPictures ShowPictures([FromBody] TextPicturesRequest request) => new(remoteImages.Show(Scope, request.Addresses));

    [HttpDelete("{draftId:guid}"), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.DraftLocked)]
    public async Task<IActionResult> DeleteAsync(Guid draftId, CancellationToken cancellationToken)
    {
        await drafts.DeleteAsync(Scope, draftId, cancellationToken);
        return NoContent();
    }

    /// <summary>Puts the current version into the mailbox's Drafts folder.</summary>
    [HttpPost("{draftId:guid}/" + Routes.DraftStoreCopy), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<IActionResult> StoreCopyAsync(Guid draftId, CancellationToken cancellationToken)
    {
        await drafts.StoreCopyAsync(Scope, draftId, cancellationToken);
        return NoContent();
    }

    /// <summary>Hands the draft over for sending. It leaves after the time to undo.</summary>
    [HttpPost("{draftId:guid}/" + Routes.DraftSend), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Send)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.StateMismatch, ProblemCodes.DraftLocked, ProblemCodes.NoRecipients,
        ProblemCodes.SenderNotGranted, ProblemCodes.RecipientRefused, ProblemCodes.TooManyRecipients, ProblemCodes.MessageTooLarge,
        ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public async Task<ActionResult<OutboxItem>> SendAsync(Guid draftId, [FromBody] SendRequest request, CancellationToken cancellationToken) =>
        await outbox.SendAsync(Scope, draftId, request, cancellationToken) is { } item ? item : CreateProblem(ProblemCodes.StateMismatch).ToResult();

    /// <summary>Lets messages go along as files.</summary>
    [HttpPost("{draftId:guid}/" + Routes.DraftAttachMessages), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody]
    [Problems(ProblemCodes.NotFound, ProblemCodes.DraftLocked, ProblemCodes.LimitExceeded)]
    public Task<DraftAttachmentList> AttachAsync(Guid draftId, [FromBody] DraftMessagesRequest request, CancellationToken cancellationToken) => drafts.AttachAsync(Scope, draftId, request.MessageIds, cancellationToken);

    [HttpDelete("{draftId:guid}/" + Routes.DraftAttachments + "/{attachmentId:guid}"), EnableRateLimiting(RateLimits.Write), Problems(ProblemCodes.DraftLocked)]
    public async Task<IActionResult> DeleteFileAsync(Guid draftId, Guid attachmentId, CancellationToken cancellationToken)
    {
        await drafts.DeleteFileAsync(Scope, draftId, attachmentId, cancellationToken);
        return NoContent();
    }
}
