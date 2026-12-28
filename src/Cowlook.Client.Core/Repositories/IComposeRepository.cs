using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IComposeRepository
{
    Task<IReadOnlyList<Draft>> ListAsync(CancellationToken cancellationToken);

    Task<Draft> CreateAsync(DraftSeed seed, CancellationToken cancellationToken);

    Task<Draft> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="etag">The version that is replaced, or null to replace any.</param>
    Task<Draft> SaveAsync(Guid id, DraftContent content, string? etag, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Puts the draft into the mailbox now, for other devices.</summary>
    Task StoreCopyAsync(Guid id, CancellationToken cancellationToken);

    UploadTarget GetUploadTarget(Guid id, string name, bool isInline);

    Task DeleteAttachmentAsync(Guid id, Guid attachmentId, CancellationToken cancellationToken);

    Task<OutboxItem> SendAsync(Guid id, SendRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<OutboxItem>> ListOutboxAsync(CancellationToken cancellationToken);

    Task<OutboxItem> CancelAsync(Guid operationId, CancellationToken cancellationToken);

    Task<OutboxItem> ResolveAsync(Guid operationId, string decision, CancellationToken cancellationToken);
}
