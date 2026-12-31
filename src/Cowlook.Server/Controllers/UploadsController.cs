using Cowlook.Contracts;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>
/// Files for a draft, and pictures for signatures. The body is the file itself, so the browser sends it from the disk and the server writes it to the disk,
/// without anybody holding it in memory.
/// </summary>
[Route(Routes.ApiPrefix + "/" + Routes.Drafts)]
public sealed class UploadsController(IDraftService drafts, ISenderService senders) : ApiControllerBase
{
    /// <param name="name">Name of the file.</param>
    /// <param name="inline">A picture inside of the text.</param>
    [HttpPost("{draftId:guid}/" + Routes.DraftAttachments), AcceptsFile, EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.DraftLocked, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge, ProblemCodes.StorageLow)]
    public Task<DraftAttachment> AddAsync(Guid draftId, [FromQuery] string name, [FromQuery] bool inline, CancellationToken cancellationToken) =>
        drafts.AddFileAsync(Scope, draftId, name, Request.ContentType, inline, Request.Body, cancellationToken);

    /// <summary>A picture for a signature or a template.</summary>
    /// <param name="name">Name of the file.</param>
    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.SignaturePictures), AcceptsFile(MaxBytes = SignatureRequest.MaxPictureBytes), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge, ProblemCodes.UnsupportedMediaType)]
    public Task<DraftAttachment> AddPictureAsync([FromQuery] string name, CancellationToken cancellationToken) => senders.AddPictureAsync(Scope, name, Request.Body, cancellationToken);
}
