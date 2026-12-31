using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Compose;

public interface IDraftService
{
    /// <summary>Starts a message: empty, as an answer, or from one in the Drafts folder.</summary>
    Task<Draft> CreateAsync(PrincipalScope scope, DraftSeed seed, CancellationToken cancellationToken);

    Task<IReadOnlyList<Draft>> ListAsync(PrincipalScope scope, bool onlyHere, CancellationToken cancellationToken);

    Task<Draft> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <returns>The stored draft, or null if it has another version by now.</returns>
    Task<Draft?> SaveAsync(PrincipalScope scope, Guid id, DraftContent content, string? etag, CancellationToken cancellationToken);

    /// <summary>For a template made from a message. Its pictures belong to the message, so the template gets its own.</summary>
    /// <returns>The text with their addresses.</returns>
    Task<string> KeepPicturesAsync(PrincipalScope scope, string html, CancellationToken cancellationToken);

    /// <summary>What would be stored of a text, without storing it.</summary>
    /// <exception cref="Core.Errors.RequestRefusedException">The text cannot be cleaned.</exception>
    Task<CleanedText> CleanAsync(PrincipalScope scope, TextCleanRequest request, CancellationToken cancellationToken);

    /// <summary>Discards the draft with its files and its copy in the mailbox.</summary>
    Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    /// <param name="isInline">A picture inside of the text.</param>
    Task<DraftAttachment> AddFileAsync(
        PrincipalScope scope, Guid id, string name, string? mediaType, bool isInline, Stream content, CancellationToken cancellationToken);

    /// <summary>Lets messages go along as files.</summary>
    /// <returns>Those that were not there yet.</returns>
    Task<DraftAttachmentList> AttachAsync(PrincipalScope scope, Guid id, IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken);

    Task DeleteFileAsync(PrincipalScope scope, Guid id, Guid attachmentId, CancellationToken cancellationToken);

    /// <summary>Opens a picture of the text for the editor.</summary>
    Task<MessageFile> OpenFileAsync(PrincipalScope scope, Guid id, Guid attachmentId, CancellationToken cancellationToken);

    /// <summary>Puts the current version into the mailbox's Drafts folder, where other programs see it.</summary>
    Task StoreCopyAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);
}
