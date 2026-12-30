using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class DraftRepository(CowlookDbContext database) : IDraftRepository
{
    public async Task<IReadOnlyList<DraftDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await InScope(scope).Where(row => row.Revision > 1).OrderByDescending(row => row.UpdatedAt).Include(row => row.Attachments).AsNoTracking()
            .ToArrayAsync(cancellationToken)).Select(ToDto)];

    public async Task<DraftDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await InScope(scope).Include(row => row.Attachments).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken) is { } row ? ToDto(row) : null;

    public void Add(AccountScope scope, DraftDto draft, long change)
    {
        var row = new DraftEntity
        {
            AccountId = scope.AccountId.Value,
            Id = draft.Id,
            Mode = draft.Mode,
            SourceId = draft.SourceId?.Value,
            InReplyTo = draft.InReplyTo,
            References = [.. draft.References],
            FromAddress = draft.From.Address,
            Subject = draft.Subject,
            Html = draft.Html,
            IsPlainText = draft.IsPlainText,
            RequestsReceipt = draft.RequestsReceipt,
            Proposal = draft.Proposal,
            CreatedAt = draft.CreatedAt,
            UpdatedAt = draft.UpdatedAt
        };
        Set(row, draft, change);
        SetCopy(row, draft.Copy);
        row.Attachments.AddRange(draft.Attachments.Select(attachment => ToEntity(scope, draft.Id, attachment)));
        database.Drafts.Add(row);
    }

    public async Task<bool> UpdateAsync(AccountScope scope, DraftDto draft, int expectedRevision, Guid? expectedLock, long change, CancellationToken cancellationToken)
    {
        // Writers take the counter of the account first, so nobody can come between this read and the commit.
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == draft.Id && row.Revision == expectedRevision && row.LockedBy == expectedLock, cancellationToken);
        if (row is null)
        {
            return false;
        }

        Set(row, draft, change);
        return true;
    }

    public async Task<(bool IsKnown, DraftCopyDto? Before)> SetCopyAsync(AccountScope scope, Guid id, DraftCopyDto? copy, long change, CancellationToken cancellationToken)
    {
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (row is null)
        {
            return (false, null);
        }

        var before = ToCopy(row);
        SetCopy(row, copy);
        row.UpdatedChange = change;
        return (true, before);
    }

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    public void AddAttachment(AccountScope scope, Guid draftId, DraftAttachmentDto attachment) => database.DraftAttachments.Add(ToEntity(scope, draftId, attachment));

    public Task DeleteAttachmentAsync(AccountScope scope, Guid draftId, Guid attachmentId, CancellationToken cancellationToken) =>
        database.DraftAttachments.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value
            && row.DraftId == draftId && row.Id == attachmentId).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteByCopyAsync(AccountScope scope, string path, IReadOnlyCollection<long> uids, CancellationToken cancellationToken)
    {
        var values = uids.ToArray();
        return Of(scope).Where(row => row.LockedBy == null && row.CopyPath == path && values.Contains(row.CopyUid!.Value)).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListWithoutCopyAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        [.. (await database.Drafts.Unscoped("drafts whose copy is out of date")
            .Where(row => row.Revision > 1 && row.LockedBy == null && row.UpdatedAt < before && (row.CopyRevision == null || row.CopyRevision != row.Revision))
            .OrderBy(row => row.UpdatedAt)
            .Select(row => new { row.Id, row.AccountId, row.Account!.PrincipalId }).Take(100).ToArrayAsync(cancellationToken))
            .Select(row => (new AccountScope(new(row.PrincipalId), new(row.AccountId)), row.Id))];

    public async Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListUntouchedAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        [.. (await database.Drafts.Unscoped("drafts nobody has written in").Where(row => row.Revision == 1 && row.LockedBy == null && row.CreatedAt < before)
            .Select(row => new { row.Id, row.AccountId, row.Account!.PrincipalId }).ToArrayAsync(cancellationToken))
            .Select(row => (new AccountScope(new(row.PrincipalId), new(row.AccountId)), row.Id))];

    private static void Set(DraftEntity row, DraftDto draft, long change)
    {
        (row.FromName, row.FromAddress) = (draft.From.Name, draft.From.Address);
        (row.To, row.Cc, row.Bcc, row.ReplyTo) = (ToColumn(draft.To), ToColumn(draft.Cc), ToColumn(draft.Bcc), ToColumn(draft.ReplyTo));
        (row.Subject, row.Html, row.IsPlainText, row.Importance, row.Revision) = (draft.Subject, draft.Html, draft.IsPlainText, (short)draft.Importance, draft.Revision);
        (row.RequestsReceipt, row.Signs, row.Encrypts) = (draft.RequestsReceipt, draft.Signs, draft.Encrypts);
        (row.LockedBy, row.UpdatedAt, row.UpdatedChange) = (draft.LockedBy, draft.UpdatedAt, change);
    }

    private static void SetCopy(DraftEntity row, DraftCopyDto? copy) =>
        (row.CopyPath, row.CopyUidValidity, row.CopyUid, row.CopyRevision) = (copy?.Path, copy?.UidValidity, copy?.Uid, copy?.Revision);

    private static DraftCopyDto? ToCopy(DraftEntity row) => row.CopyPath is null ? null : new(row.CopyPath, row.CopyUidValidity!.Value, row.CopyUid!.Value, row.CopyRevision!.Value);

    private static DraftAttachmentEntity ToEntity(AccountScope scope, Guid draftId, DraftAttachmentDto attachment) => new()
    {
        AccountId = scope.AccountId.Value,
        Id = attachment.Id,
        DraftId = draftId,
        Name = attachment.Name,
        MediaType = attachment.MediaType,
        Size = attachment.Size,
        ContentId = attachment.ContentId,
        SourceId = attachment.SourceId?.Value,
        SourcePart = attachment.SourcePart
    };

    private static AddressColumn[] ToColumn(IEnumerable<RemoteAddress> addresses) => [.. addresses.Select(address => new AddressColumn(address.Name, address.Address))];

    private static RemoteAddress[] ToAddresses(AddressColumn[] column) => [.. column.Select(address => new RemoteAddress(address.N, address.A))];

    private static DraftDto ToDto(DraftEntity row) => new(row.Id, new(row.AccountId), row.Mode, row.SourceId is { } source ? new MessageId(source) : null, row.InReplyTo,
        row.References, new(row.FromName, row.FromAddress), ToAddresses(row.To), ToAddresses(row.Cc), ToAddresses(row.Bcc), row.Subject, row.Html, row.Importance,
        row.Revision, row.LockedBy,
        ToCopy(row), row.CreatedAt, row.UpdatedAt,
        [.. row.Attachments.OrderBy(attachment => attachment.Id).Select(attachment => new DraftAttachmentDto(attachment.Id, attachment.Name, attachment.MediaType,
            attachment.Size, attachment.ContentId, attachment.SourceId is { } id ? new MessageId(id) : null, attachment.SourcePart))], row.IsPlainText, row.Proposal, row.RequestsReceipt, row.Signs, row.Encrypts) { ReplyTo = ToAddresses(row.ReplyTo) };

    private IQueryable<DraftEntity> InScope(PrincipalScope scope) => database.Drafts.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<DraftEntity> Of(AccountScope scope) => InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value);
}
