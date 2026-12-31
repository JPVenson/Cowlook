using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IComposeRepository
{
    /// <summary>Drafts the mailbox has no copy of, although it should have one by now.</summary>
    Task<IReadOnlyList<Draft>> ListOnlyHereAsync(CancellationToken cancellationToken);

    Task<Draft> CreateAsync(DraftSeed seed, CancellationToken cancellationToken);

    Task<Draft> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="etag">The version that is replaced, or null to replace any.</param>
    Task<Draft> SaveAsync(Guid id, DraftContent content, string? etag, CancellationToken cancellationToken);

    /// <summary>Asks what of a text can be sent. Nothing is stored.</summary>
    Task<CleanedText> CleanAsync(TextCleanRequest request, CancellationToken cancellationToken);

    Task<TextPictures> ShowPicturesAsync(TextPicturesRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Puts the draft into the mailbox now, for other devices.</summary>
    Task StoreCopyAsync(Guid id, CancellationToken cancellationToken);

    UploadTarget GetUploadTarget(Guid id, string name, bool isInline);

    Task<IReadOnlyList<DraftAttachment>> AttachMessagesAsync(Guid id, IReadOnlyList<Guid> messageIds, CancellationToken cancellationToken);
    Task DeleteAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken);

    Task<OutboxItem> SendAsync(Guid id, SendRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboxItem>> ListOutboxAsync(CancellationToken cancellationToken);

    Task<OutboxItem> CancelAsync(Guid operationId, CancellationToken cancellationToken);

    Task<OutboxItem> ResolveAsync(Guid operationId, string decision, CancellationToken cancellationToken);

    Task<OutboxItem> RescheduleAsync(Guid operationId, DateTimeOffset? sendAt, CancellationToken cancellationToken);

    Task<OutboxItem> StoreSentCopyAsync(Guid operationId, CancellationToken cancellationToken);

    /// <summary>Where the browser gets the message as it left.</summary>
    string GetMessageAddress(Guid operationId);
}
