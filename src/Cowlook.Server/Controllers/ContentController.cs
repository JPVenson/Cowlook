using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Http;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Groupware;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

/// <summary>Pictures and downloads. A failure is a bare status, because nobody reads more in a picture.</summary>
[Route(Routes.ApiPrefix), ContentEndpoint, EnableRateLimiting(RateLimits.Content)]
public sealed class ContentController(
    IMessageContentService messages, IRemoteImageService remoteImages, IDraftService drafts, IContactService contacts, IOutboxService outbox, IExportService exports,
    IFolderExportService folders, IEventService events, ISenderService senders) : ControllerBase
{
    private PrincipalScope Scope => SessionCookie.FindSession(HttpContext)!.Scope;

    /// <param name="inline">Show a picture instead of saving it.</param>
    /// <param name="pdf">Show a PDF in the browser instead of saving it.</param>
    [HttpGet("messages/{messageId:guid}/parts/{partId}")]
    public Task<IActionResult> GetPartAsync(Guid messageId, string partId, [FromQuery] bool inline, [FromQuery] bool pdf, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await messages.OpenPartAsync(Scope, messageId, partId, cancellationToken);
        return new SafeFileResult(file.Content, inline ? null : file.Name, showsPdf: pdf);
    });

    /// <param name="inline">Show the source as text instead of saving it.</param>
    [HttpGet("messages/{messageId:guid}/raw")]
    public Task<IActionResult> GetRawAsync(Guid messageId, [FromQuery] bool inline, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await messages.OpenRawAsync(Scope, messageId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name, shownAs: inline ? "text/plain; charset=utf-8" : null);
    });

    /// <summary>A message whose fate is unknown, or whose copy could not be stored.</summary>
    [HttpGet("outbox/{operationId:guid}/message")]
    public Task<IActionResult> GetOutboxMessageAsync(Guid operationId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await outbox.OpenMessageAsync(Scope, operationId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name);
    });

    /// <summary>A file that lies inside of an event.</summary>
    [HttpGet(Routes.Events + "/{eventId:guid}/files/{fileId}")]
    public Task<IActionResult> GetEventFileAsync(Guid eventId, string fileId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await events.OpenFileAsync(Scope, eventId, fileId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name);
    });

    [HttpGet("messages/{messageId:guid}/attachments/archive")]
    public Task<IActionResult> GetArchiveAsync(Guid messageId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await messages.OpenArchiveAsync(Scope, messageId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name);
    });

    [HttpGet("images/parts/{messageId:guid}/{partId}")]
    public Task<IActionResult> GetInlineImageAsync(Guid messageId, string partId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await messages.OpenPartAsync(Scope, messageId, partId, cancellationToken);
        return new SafeFileResult(file.Content, downloadName: null, file.IsSecret ? null : TimeSpan.FromDays(1));
    });

    [HttpGet("images/drafts/{draftId:guid}/{attachmentId:guid}")]
    public Task<IActionResult> GetDraftImageAsync(Guid draftId, Guid attachmentId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await drafts.OpenFileAsync(Scope, draftId, attachmentId, cancellationToken);
        return new SafeFileResult(file.Content, downloadName: null, file.IsSecret ? null : TimeSpan.FromDays(1));
    });

    [HttpGet("images/signatures/{pictureId:guid}")]
    public Task<IActionResult> GetSignatureImageAsync(Guid pictureId, CancellationToken cancellationToken) => SendAsync(async () =>
        new SafeFileResult((await senders.OpenPictureAsync(Scope, pictureId, cancellationToken)).Content, downloadName: null, TimeSpan.FromDays(1)));

    [HttpGet("calendars/{calendarId:guid}/export"), EnableRateLimiting(RateLimits.Export)]
    public Task<IActionResult> ExportCalendarAsync(Guid calendarId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await exports.ExportCalendarAsync(Scope, calendarId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name);
    });

    [HttpGet("address-books/{bookId:guid}/export"), EnableRateLimiting(RateLimits.Export)]
    public Task<IActionResult> ExportBookAsync(Guid bookId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var file = await exports.ExportBookAsync(Scope, bookId, cancellationToken);
        return new SafeFileResult(file.Content, file.Name);
    });

    [HttpGet("contacts/{contactId:guid}/photo")]
    public Task<IActionResult> GetContactPhotoAsync(Guid contactId, CancellationToken cancellationToken) => SendAsync(async () =>
        new SafeFileResult(new MemoryStream(await contacts.ReadPhotoAsync(Scope, contactId, cancellationToken)), downloadName: null, TimeSpan.FromMinutes(10)));

    [HttpGet("images/remote/{token}")]
    public async Task<IActionResult> GetRemoteImageAsync(string token, CancellationToken cancellationToken) =>
        await remoteImages.FetchAsync(Scope, token, cancellationToken) is { } image
            ? new SafeFileResult(new MemoryStream(image), downloadName: null, TimeSpan.FromHours(1))
            : NotFound();

    [HttpGet("folders/{folderId:guid}/export"), EnableRateLimiting(RateLimits.Export)]
    public Task<IActionResult> ExportFolderAsync(Guid folderId, CancellationToken cancellationToken) => SendAsync(async () =>
    {
        var export = await folders.PrepareAsync(Scope, folderId, cancellationToken);
        return new ArchiveResult(export.Name, (target, stop) => folders.WriteAsync(export, target, stop));
    });

    private async Task<IActionResult> SendAsync<T>(Func<Task<T>> open)
        where T : IActionResult
    {
        try
        {
            return await open();
        }
        catch (ResourceNotFoundException)
        {
            return StatusCode(StatusCodes.Status404NotFound);
        }
        catch (RequestRefusedException exception) when (exception.Code == ProblemCodes.RateLimited)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or CredentialRefusedException or FolderChangedException or BackEndRefusedException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
