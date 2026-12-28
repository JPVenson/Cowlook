using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IDraftRepository
{
    /// <summary>Drafts nobody has sent or discarded, the latest first. Untouched ones are left out.</summary>
    Task<IReadOnlyList<DraftDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    Task<DraftDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken);

    void Add(AccountScope scope, DraftDto draft, long change);

    /// <summary>Stores content and lock. Attachments and the copy in the mailbox have methods of their own.</summary>
    /// <param name="expectedLock">The operation that sends the draft, or null for a draft nobody sends.</param>
    /// <returns>False if the draft has another revision or another lock by now.</returns>
    Task<bool> UpdateAsync(AccountScope scope, DraftDto draft, int expectedRevision, Guid? expectedLock, long change, CancellationToken cancellationToken);

    /// <summary>Notes where the copy in the mailbox is. It is true whatever has become of the text and the lock meanwhile.</summary>
    /// <returns>Whether the draft is still there, and the copy it had until now.</returns>
    Task<(bool IsKnown, DraftCopyDto? Before)> SetCopyAsync(AccountScope scope, Guid id, DraftCopyDto? copy, long change, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);

    void AddAttachment(AccountScope scope, Guid draftId, DraftAttachmentDto attachment);

    Task DeleteAttachmentAsync(AccountScope scope, Guid draftId, Guid attachmentId, CancellationToken cancellationToken);

    /// <summary>Forgets drafts whose copies somebody has deleted from the Drafts folder.</summary>
    Task DeleteByCopyAsync(AccountScope scope, string path, IReadOnlyCollection<long> uids, CancellationToken cancellationToken);

    /// <summary>Drafts of everybody whose copy in the mailbox is out of date. For the worker only.</summary>
    Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListWithoutCopyAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Drafts of everybody that were opened and never written in. For the clean-up only.</summary>
    Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListUntouchedAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
