using System.ComponentModel.DataAnnotations;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Cowlook.Server.Controllers;

[Route(Routes.ApiPrefix + "/" + Routes.Folders)]
public sealed class FoldersController(IFolderService folders, IFolderCommandService commands, IFolderOrderService order, IFolderSharingService sharing,
    IMessageImportService imports, IFolderExportService exports) : ApiControllerBase
{
    /// <param name="accountIds">Repeat <c>accountId</c> to select accounts. Omit it for all of them.</param>
    [HttpGet, Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound)]
    public async Task<FolderListResponse> ListAsync(
        [FromQuery(Name = "accountId")] Guid[] accountIds, CancellationToken cancellationToken) =>
        new(await folders.ListAsync(Scope, [.. accountIds.Select(id => new AccountId(id))], cancellationToken));

    [HttpPost, RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<FolderSummary> CreateAsync([FromBody] FolderCreateRequest request, CancellationToken cancellationToken) =>
        commands.CreateAsync(Scope, request, cancellationToken);

    [HttpPatch("{folderId:guid}"), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.BadRequest, ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.PayloadTooLarge,
        ProblemCodes.UnsupportedMediaType, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<FolderSummary> ChangeAsync(Guid folderId, [FromBody] FolderChangeRequest request, CancellationToken cancellationToken) =>
        commands.ChangeAsync(Scope, folderId, request, cancellationToken);

    /// <summary>Puts the messages of a file into a folder: one message, a ZIP file or an mbox file. The answer says whether the same file has to be sent once more.</summary>
    /// <param name="start">From the answer to the request before. 0 to begin.</param>
    [HttpPost("{folderId:guid}/" + Routes.FolderImport), AcceptsFile, EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.NoMessages, ProblemCodes.LimitExceeded, ProblemCodes.PayloadTooLarge, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<ImportResponse> ImportAsync(Guid folderId, [FromQuery] int start, CancellationToken cancellationToken) => imports.ImportAsync(Scope, folderId, Request.Body, start, cancellationToken);

    /// <summary>Whether the folder can be saved as a file now. The download itself has no way to say why not.</summary>
    [HttpGet("{folderId:guid}/" + Routes.FolderExportCheck), Problems(ProblemCodes.NotFound)]
    public Task<FolderExportCheck> CheckExportAsync(Guid folderId, CancellationToken cancellationToken) => exports.CheckAsync(Scope, folderId, cancellationToken);

    [HttpPost("/" + Routes.ApiPrefix + "/" + Routes.FolderOrder), RequestSizeLimit(64 * 1024), EnableRateLimiting(RateLimits.Write), TakesBody, Problems(ProblemCodes.NotFound)]
    public async Task<IActionResult> ArrangeAsync([FromBody] FolderArrangeRequest request, CancellationToken cancellationToken)
    {
        await order.ArrangeAsync(Scope, request, cancellationToken);
        return NoContent();
    }

    /// <param name="parentId">The parent the person saw. Omit it for a folder at the top.</param>
    /// <param name="permanent">Delete the folder with its messages instead of moving it to the trash.</param>
    [HttpDelete("{folderId:guid}"), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<IActionResult> DeleteAsync(
        Guid folderId, [FromQuery] Guid? parentId, [FromQuery] bool permanent, CancellationToken cancellationToken)
    {
        await commands.DeleteAsync(Scope, folderId, parentId, permanent, cancellationToken);
        return NoContent();
    }

    [HttpPost("{folderId:guid}/" + Routes.FolderEmpty), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<FolderActionResponse> EmptyAsync(Guid folderId, CancellationToken cancellationToken) =>
        new(await commands.EmptyAsync(Scope, folderId, cancellationToken));

    [HttpPost("{folderId:guid}/" + Routes.FolderMarkAllRead), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<FolderActionResponse> MarkAllReadAsync(Guid folderId, CancellationToken cancellationToken) =>
        await commands.MarkAllReadAsync(Scope, folderId, cancellationToken);

    /// <summary>Makes those messages unread again that were unread before all of them were marked as read.</summary>
    /// <param name="undoId">From the answer to that request. It is known for an hour.</param>
    [HttpPost("{folderId:guid}/" + Routes.FolderUndoMarkAllRead), EnableRateLimiting(RateLimits.Write)]
    [Problems(ProblemCodes.ValidationFailed, ProblemCodes.NotFound, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public async Task<FolderActionResponse> UndoMarkAllReadAsync(Guid folderId, [FromQuery, Required] Guid undoId, CancellationToken cancellationToken) =>
        new(await commands.UndoMarkAllReadAsync(Scope, folderId, undoId, cancellationToken));

    /// <summary>Who else may use the folder.</summary>
    [HttpGet("{folderId:guid}/" + Routes.FolderShares), Problems(ProblemCodes.NotFound, ProblemCodes.UnsupportedByAccount, ProblemCodes.ProviderUnreachable, ProblemCodes.ProviderRefused)]
    public Task<FolderShareList> ListSharesAsync(Guid folderId, CancellationToken cancellationToken) => sharing.ListAsync(Scope, folderId, cancellationToken);

    [HttpPut("{folderId:guid}/" + Routes.FolderShares), RequestSizeLimit(8 * 1024), EnableRateLimiting(RateLimits.Write), GroupwareProblems, TakesBody]
    public Task<FolderShareList> ShareAsync(Guid folderId, [FromBody] FolderShareRequest request, CancellationToken cancellationToken) =>
        sharing.ShareAsync(Scope, folderId, request, cancellationToken);

    /// <param name="person">Of an entry of the list.</param>
    /// <param name="scope"><c>folder</c>, <c>below</c> or <c>mailbox</c>.</param>
    [HttpDelete("{folderId:guid}/" + Routes.FolderShares), EnableRateLimiting(RateLimits.Write), GroupwareProblems]
    public Task<FolderShareList> UnshareAsync(Guid folderId, [FromQuery, Required, StringLength(320)] string person,
        [FromQuery, AllowedValues("folder", "below", "mailbox")] string scope = "folder", CancellationToken cancellationToken = default) =>
        sharing.UnshareAsync(Scope, folderId, person, scope, cancellationToken);
}
