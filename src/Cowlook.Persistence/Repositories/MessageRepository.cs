using System.Linq.Expressions;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class MessageRepository(CowlookDbContext database) : IMessageRepository
{
    private const int RecipientsInList = 3;

    public async Task<IReadOnlyList<MessagePlaceDto>> ListPlacesAsync(PrincipalScope scope, IReadOnlyCollection<FolderId> folderIds,
        MessageFilterDto filter, MessageSortKey sort, CancellationToken cancellationToken)
    {
        var folders = folderIds.Select(id => id.Value).ToArray();
        var rows = Apply(filter, InScope(scope).Where(row => folders.Contains(row.FolderId) && !row.IsDeleted));
        Expression<Func<MessageEntity, MessagePlaceDto>> toPlace = sort switch
        {
            MessageSortKey.From => row => new(new(row.Id), new(row.ThreadId), new(row.FolderId), row.ReceivedAt, row.IsPinned, row.FromName ?? row.FromAddress ?? "", 0),
            MessageSortKey.Subject => row => new(new(row.Id), new(row.ThreadId), new(row.FolderId), row.ReceivedAt, row.IsPinned, row.Subject ?? "", 0),
            MessageSortKey.Size => row => new(new(row.Id), new(row.ThreadId), new(row.FolderId), row.ReceivedAt, row.IsPinned, null, row.Size),
            MessageSortKey.Importance => row => new(new(row.Id), new(row.ThreadId), new(row.FolderId), row.ReceivedAt, row.IsPinned, null, row.Importance),
            _ => row => new(new(row.Id), new(row.ThreadId), new(row.FolderId), row.ReceivedAt, row.IsPinned, null, 0)
        };
        return await rows.Select(toPlace).ToArrayAsync(cancellationToken);
    }

    public Task<int> CountAsync(PrincipalScope scope, IReadOnlyCollection<FolderId> folderIds, MessageFilterDto filter, CancellationToken cancellationToken)
    {
        var folders = folderIds.Select(id => id.Value).ToArray();
        return Apply(filter, InScope(scope).Where(row => folders.Contains(row.FolderId) && !row.IsDeleted)).CountAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MessageDto>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken)
    {
        var values = ids.Select(id => id.Value).ToArray();
        return [.. (await InScope(scope).Where(row => values.Contains(row.Id)).AsNoTracking().ToArrayAsync(cancellationToken)).Select(ToDto)];
    }

    public async Task<IReadOnlyList<ThreadMemberDto>> ListThreadMembersAsync(
        PrincipalScope scope, IReadOnlyCollection<ThreadId> threadIds, CancellationToken cancellationToken)
    {
        var values = threadIds.Select(id => id.Value).ToArray();
        return await InScope(scope).Where(row => values.Contains(row.ThreadId) && !row.IsDeleted)
            .Select(row => new ThreadMemberDto(new ThreadId(row.ThreadId), new MessageId(row.Id), new FolderId(row.FolderId), row.ReceivedAt,
                row.FromName ?? row.FromAddress, row.IsSeen, row.IsFlagged, row.IsPinned, row.HasAttachments, row.InvitationMethod != null,
                row.Importance, row.IsAnswered, row.IsForwarded, row.IsDraft))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<MessageDetailDto?> FindDetailAsync(PrincipalScope scope, MessageId id, CancellationToken cancellationToken)
    {
        var row = await InScope(scope).Where(row => row.Id == id.Value).Include(row => row.Detail).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return row?.Detail is not { } detail ? null : new(ToDto(row), ToAddresses(detail.To), ToAddresses(detail.Cc), ToAddresses(detail.Bcc),
            ToAddresses(detail.ReplyTo), detail.SenderAddress is null ? null : new(detail.SenderName, detail.SenderAddress),
            detail.InternetMessageId, detail.References, detail.DraftKey);
    }

    public async Task<IReadOnlyList<MessageDto>> ListSentAboutAsync(AccountScope scope, string internetMessageId, DateTimeOffset after, CancellationToken cancellationToken) =>
    [
        .. (await InScope(new(scope.PrincipalId))
            .Where(row => row.AccountId == scope.AccountId.Value && row.Folder!.Container!.Role == FolderRoles.Sent && !row.IsDeleted && row.ReceivedAt >= after && row.Detail!.References.Contains(internetMessageId))
            .OrderByDescending(row => row.ReceivedAt).Include(row => row.Detail).AsNoTracking().ToArrayAsync(cancellationToken))
            // The last id is the message it was written about. The others come before that in the conversation.
            .Where(row => row.Detail!.References[^1] == internetMessageId).Select(ToDto)
    ];

    public async Task<IReadOnlyList<MessageTargetDto>> ListTargetsAsync(
        PrincipalScope scope, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken)
    {
        var values = ids.Select(id => id.Value).ToArray();
        return await InScope(scope).Where(row => values.Contains(row.Id))
            .Select(row => new MessageTargetDto(new MessageId(row.Id), new ThreadId(row.ThreadId), new AccountScope(scope.PrincipalId, new AccountId(row.AccountId)),
                new FolderId(row.FolderId), row.Folder!.Container!.RemoteKey, row.Folder!.UidValidity ?? 0, row.Uid, row.IsSeen, row.IsFlagged, row.IsPinned, row.Keywords))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MessageFactsDto>> ListFactsAsync(PrincipalScope scope, FolderId folderId, CancellationToken cancellationToken) =>
    [
        .. (await InScope(scope).Where(row => row.FolderId == folderId.Value).OrderByDescending(row => row.ReceivedAt).ThenByDescending(row => row.Uid)
            .Select(row => new { row.Id, row.Uid, row.FromAddress, row.Detail!.To, row.Detail!.Cc, row.Subject, row.Size, row.HasAttachments }).ToListAsync(cancellationToken))
            .Select(row => new MessageFactsDto(new(row.Id), row.Uid, row.FromAddress, AddressesOf(row.To), AddressesOf(row.Cc), row.Subject, row.Size, row.HasAttachments))
    ];

    public async Task<IReadOnlyDictionary<long, MessageId>> FindByUidAsync(
        AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, CancellationToken cancellationToken)
    {
        var values = uids.ToArray();
        return await Of(scope, folderId).Where(row => values.Contains(row.Uid)).ToDictionaryAsync(row => row.Uid, row => new MessageId(row.Id), cancellationToken);
    }

    public async Task<AppliedStepDto> ApplyAsync(AccountScope scope, FolderId folderId, FolderStep reading, string ownAddress,
        string? syncedToken, long change, CancellationToken cancellationToken)
    {
        var folder = await FindFolderAsync(scope, folderId, cancellationToken);
        var hasChanged = false;
        if (reading.IsReset)
        {
            hasChanged = await Of(scope, folderId).ExecuteDeleteAsync(cancellationToken) != 0;
        }

        if (reading.Removed.Count != 0)
        {
            var removed = reading.Removed.ToArray();
            hasChanged |= await Of(scope, folderId).Where(row => removed.Contains(row.Uid)).ExecuteDeleteAsync(cancellationToken) != 0;
        }

        // A message is described again after an interrupted reading. Its marks may be newer than those that are stored.
        var marks = reading.Marks.Concat(reading.Messages.Select(message => new RemoteMarks(message.Uid, message.Marks)))
            .GroupBy(item => item.Uid).ToDictionary(group => group.Key, group => group.Last().Marks);
        var known = new HashSet<long>();
        foreach (var uids in marks.Keys.Chunk(1000))
        {
            foreach (var row in await Of(scope, folderId).Where(row => uids.Contains(row.Uid)).AsTracking().ToArrayAsync(cancellationToken))
            {
                known.Add(row.Uid);
                Set(row, marks[row.Uid]);
                hasChanged |= database.Entry(row).State == EntityState.Modified;
            }
        }

        var fresh = reading.Messages.Where(message => known.Add(message.Uid)).ToArray();
        var threads = await new ThreadAssigner(database, scope).AssignAsync(fresh, cancellationToken);
        var added = fresh.Select((message, index) => Create(scope, folderId, message, threads[index], ownAddress)).ToArray();
        database.Messages.AddRange(added);
        hasChanged |= added.Length != 0;
        if (hasChanged || reading.Cursor.CoveredFrom != folder.CoveredFrom)
        {
            folder.ContentChange = change;
        }

        (folder.UidValidity, folder.UidNext, folder.HighestModSeq, folder.CoveredFrom) =
            (reading.Cursor.UidValidity, reading.Cursor.UidNext, reading.Cursor.HighestModSeq, reading.Cursor.CoveredFrom);
        folder.SyncedToken = syncedToken ?? folder.SyncedToken;
        await database.SaveChangesAsync(cancellationToken);
        return new([.. added.Select(row => new MessageId(row.Id))], hasChanged, await Of(scope, folderId).CountAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<RemoteMarks>> ListMarksAsync(AccountScope scope, FolderId folderId, CancellationToken cancellationToken) =>
        [.. (await Of(scope, folderId).Select(row => new
            {
                row.Uid, row.IsSeen, row.IsFlagged, row.IsAnswered, row.IsForwarded, row.IsDraft, row.IsDeleted, row.Keywords
            }).ToArrayAsync(cancellationToken))
            .Select(row => new RemoteMarks(row.Uid, new(row.IsSeen, row.IsFlagged, row.IsAnswered, row.IsForwarded, row.IsDraft, row.IsDeleted, row.Keywords)))];

    public async Task<IReadOnlyList<(FolderId Folder, int Messages, long Bytes)>> ListSizesAsync(AccountScope scope, CancellationToken cancellationToken) =>
        [.. (await database.Messages.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value)
            .GroupBy(row => row.FolderId).Select(group => new { group.Key, Messages = group.Count(), Bytes = group.Sum(row => row.Size) }).ToArrayAsync(cancellationToken))
            .Select(row => (new FolderId(row.Key), row.Messages, row.Bytes))];

    public async Task<IReadOnlyList<NewsletterDto>> ListNewslettersAsync(AccountScope scope, int limit, CancellationToken cancellationToken)
    {
        string[] elsewhere = [FolderRoles.Junk, FolderRoles.Trash, FolderRoles.Sent, FolderRoles.Drafts];
        var found = await InScope(new(scope.PrincipalId))
            .Where(row => row.AccountId == scope.AccountId.Value && row.IsNewsletter && !row.IsDeleted && row.FromAddress != null && !elsewhere.Contains(row.Folder!.Container!.Role ?? ""))
#pragma warning disable CA1304, CA1311 // This is lower() of the database, and no culture is involved.
            .GroupBy(row => row.FromAddress!.ToLower())
#pragma warning restore CA1304, CA1311
            .Select(group => new { Address = group.Key, Count = group.Count(), Unread = group.Count(row => !row.IsSeen), Latest = group.OrderByDescending(row => row.ReceivedAt).Select(row => new { row.Id, row.FromName, row.ReceivedAt }).First() })
            .OrderByDescending(row => row.Count).ThenBy(row => row.Address).Take(limit).ToArrayAsync(cancellationToken);
        return [.. found.Select(row => new NewsletterDto(row.Address, row.Latest.FromName, row.Count, row.Unread, row.Latest.ReceivedAt, new(row.Latest.Id)))];
    }

    public async Task<(IReadOnlyList<MessageDto> Messages, MessageId? Last)> ListAddressedToAsync(AccountScope scope, string address, MessageId? after, int limit, CancellationToken cancellationToken)
    {
        string[] elsewhere = [FolderRoles.Trash, FolderRoles.Sent, FolderRoles.Drafts];
        var last = after?.Value ?? Guid.Empty;
        var found = await InScope(new(scope.PrincipalId)).Include(row => row.Detail).AsNoTracking()
            .Where(row => row.AccountId == scope.AccountId.Value && row.Id > last && !row.IsDeleted && !elsewhere.Contains(row.Folder!.Container!.Role ?? "")
                && EF.Functions.Like(row.Detail!.SearchText, $"%{Escape(SearchText.Fold(address))}%", "\\"))
            .OrderBy(row => row.Id).Take(limit).ToArrayAsync(cancellationToken);

        // The text has every address and every subject that contains it.
        return ([.. found.Where(row => row.Detail!.To.Concat(row.Detail.Cc).Any(recipient => recipient.A.Equals(address, StringComparison.OrdinalIgnoreCase))).Select(ToDto)],
            found is [.., var end] ? new(end.Id) : null);
    }

    public async Task ChangeMarksAsync(AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, MarkChange marks, long change,
        CancellationToken cancellationToken)
    {
        var folder = await FindFolderAsync(scope, folderId, cancellationToken);
        var values = uids.ToArray();
        foreach (var row in await Of(scope, folderId).Where(row => values.Contains(row.Uid)).AsTracking().ToArrayAsync(cancellationToken))
        {
            row.IsSeen = marks.IsSeen ?? row.IsSeen;
            row.IsFlagged = marks.IsFlagged ?? row.IsFlagged;
            row.IsAnswered = marks.IsAnswered ?? row.IsAnswered;
            row.IsForwarded = marks.IsForwarded ?? row.IsForwarded;
            row.IsPinned = marks.IsPinned ?? row.IsPinned;
            row.Keywords = [.. row.Keywords.Except(marks.Removed ?? []).Union(marks.Added ?? []).Where(keyword => keyword is not (MessageMarks.PinKeyword or "$forwarded"))
                .Concat(row.IsPinned ? [MessageMarks.PinKeyword] : []).Concat(row.IsForwarded ? ["$forwarded"] : []).Order(StringComparer.Ordinal)];
        }

        folder.ContentChange = change;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task RelocateAsync(AccountScope scope, FolderId source, FolderId target, IReadOnlyDictionary<long, long> newUids, long change,
        CancellationToken cancellationToken)
    {
        var folders = new[] { await FindFolderAsync(scope, source, cancellationToken), await FindFolderAsync(scope, target, cancellationToken) };
        var (old, moved) = (newUids.Keys.ToArray(), newUids.Values.ToArray());

        // The next reading of the destination may have been faster.
        await Of(scope, target).Where(row => moved.Contains(row.Uid)).ExecuteDeleteAsync(cancellationToken);
        foreach (var row in await Of(scope, source).Where(row => old.Contains(row.Uid)).AsTracking().ToArrayAsync(cancellationToken))
        {
            (row.FolderId, row.Uid) = (target.Value, newUids[row.Uid]);
        }

        foreach (var folder in folders)
        {
            folder.ContentChange = change;
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(
        AccountScope scope, FolderId folderId, IReadOnlyCollection<long> uids, long change, CancellationToken cancellationToken)
    {
        var folder = await FindFolderAsync(scope, folderId, cancellationToken);
        var values = uids.ToArray();
        await Of(scope, folderId).Where(row => values.Contains(row.Uid)).ExecuteDeleteAsync(cancellationToken);
        folder.ContentChange = change;
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<long>> ListWithoutPreviewAsync(
        AccountScope scope, FolderId folderId, IReadOnlyCollection<MessageId> ids, CancellationToken cancellationToken)
    {
        var values = ids.Select(id => id.Value).ToArray();
        return await Of(scope, folderId).Where(row => values.Contains(row.Id) && row.Preview == null).Select(row => row.Uid).ToArrayAsync(cancellationToken);
    }

    public async Task SetPreviewsAsync(
        AccountScope scope, FolderId folderId, IReadOnlyDictionary<long, string> previews, long change, CancellationToken cancellationToken)
    {
        var folder = await FindFolderAsync(scope, folderId, cancellationToken);
        var uids = previews.Keys.ToArray();
        foreach (var row in await Of(scope, folderId).Where(row => uids.Contains(row.Uid)).Include(row => row.Detail).AsTracking().ToArrayAsync(cancellationToken))
        {
            row.Preview = previews[row.Uid];
            row.Detail!.SearchText += $"\n{SearchText.Fold(row.Preview)}";
        }

        folder.ContentChange = change;
        await database.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<MessageEntity> Apply(MessageFilterDto filter, IQueryable<MessageEntity> rows)
    {
        if (filter is { Words: { } words, Hits: { Count: > 0 } hits })
        {
            var patterns = words.Select(word => $"%{Escape(word)}%").ToArray();
            var ids = hits.Select(hit => hit.Value).ToArray();
            rows = rows.Where(row => ids.Contains(row.Id) || patterns.All(pattern => EF.Functions.Like(row.Detail!.SearchText, pattern)));
        }
        else
        {
            foreach (var word in filter.Words ?? [])
            {
                rows = rows.Where(row => row.Detail!.SearchText.Contains(word));
            }
        }

        rows = filter.From is { } from ? rows.Where(row => EF.Functions.ILike((row.FromName ?? "") + " " + (row.FromAddress ?? ""), $"%{Escape(from)}%", "\\")) : rows;
        rows = filter.Subject is { } subject ? rows.Where(row => EF.Functions.ILike(row.Subject ?? "", $"%{Escape(subject)}%", "\\")) : rows;
        rows = filter.FileName is { } fileName ? rows.Where(row => row.Files.Any(file => EF.Functions.ILike(file, $"%{Escape(fileName)}%", "\\"))) : rows;
        rows = filter.To is { } to ? rows.Where(row => EF.Functions.ILike((string)(object)row.ToSummary, $"%{Escape(to)}%", "\\")) : rows;
        rows = filter.IsUnread is { } isUnread ? rows.Where(row => row.IsSeen != isUnread) : rows;
        rows = filter.IsFlagged is { } isFlagged ? rows.Where(row => row.IsFlagged == isFlagged) : rows;
        rows = filter.IsPinned is { } isPinned ? rows.Where(row => row.IsPinned == isPinned) : rows;
        rows = filter.HasAttachments is { } hasAttachments ? rows.Where(row => row.HasAttachments == hasAttachments) : rows;
        rows = filter.IsToMe is { } isToMe ? rows.Where(row => row.IsToMe == isToMe) : rows;
        rows = filter.HasInvitation is { } hasInvitation ? rows.Where(row => (row.InvitationMethod != null) == hasInvitation) : rows;
        rows = filter.IsImportant is { } isImportant ? rows.Where(row => (row.Importance > 0) == isImportant) : rows;
        rows = filter.Keyword is { } keyword ? rows.Where(row => row.Keywords.Contains(keyword)) : rows;
        rows = filter.After is { } after ? rows.Where(row => row.ReceivedAt >= after) : rows;
        rows = filter.Before is { } before ? rows.Where(row => row.ReceivedAt < before) : rows;
        return filter.MinSize is { } minSize ? rows.Where(row => row.Size >= minSize) : rows;
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static void Set(MessageEntity row, MessageMarks marks)
    {
        (row.IsSeen, row.IsFlagged, row.IsAnswered, row.IsForwarded, row.IsDraft, row.IsDeleted, row.IsPinned) =
            (marks.IsSeen, marks.IsFlagged, marks.IsAnswered, marks.IsForwarded, marks.IsDraft, marks.IsDeleted, marks.IsPinned);
        if (!row.Keywords.SequenceEqual(marks.Keywords))
        {
            row.Keywords = [.. marks.Keywords];
        }
    }

    private static MessageEntity Create(AccountScope scope, FolderId folderId, RemoteMessage message, Guid threadId, string ownAddress)
    {
        var id = Guid.CreateVersion7();
        var recipients = message.To.Concat(message.Cc);
        var row = new MessageEntity
        {
            AccountId = scope.AccountId.Value,
            Id = id,
            FolderId = folderId.Value,
            ThreadId = threadId,
            Uid = message.Uid,
            ReceivedAt = message.ReceivedAt,
            SentAt = message.SentAt,
            Size = message.Size,
            HasAttachments = message.HasAttachments,
            Files = [.. message.Files ?? []],
            IsToMe = recipients.Any(recipient => recipient.Address.Equals(ownAddress, StringComparison.OrdinalIgnoreCase)),
            InvitationMethod = message.InvitationMethod,
            IsNewsletter = message.IsNewsletter,
            Importance = (short)message.Importance,
            FromName = message.From?.Name,
            FromAddress = message.From?.Address,
            ToSummary = ToColumn(message.To.Take(RecipientsInList)),
            ToCount = message.To.Count,
            Subject = message.Subject,
            Preview = message.Preview,
            Detail = new()
            {
                AccountId = scope.AccountId.Value,
                MessageId = id,
                InternetMessageId = message.MessageId,
                References = [.. message.References],
                To = ToColumn(message.To),
                Cc = ToColumn(message.Cc),
                Bcc = ToColumn(message.Bcc),
                ReplyTo = ToColumn(message.ReplyTo),
                SenderName = message.Sender?.Name,
                SenderAddress = message.Sender?.Address,
                DraftKey = message.DraftKey,
                SearchText = SearchText.Fold(string.Join('\n', new[] { message.Subject, message.From?.Name, message.From?.Address, message.Preview }
                    .Concat(recipients.SelectMany(recipient => new[] { recipient.Name, recipient.Address })).Concat(message.Files ?? []).OfType<string>()))
            }
        };
        Set(row, message.Marks);
        return row;
    }

    private static AddressColumn[] ToColumn(IEnumerable<RemoteAddress> addresses) => [.. addresses.Select(address => new AddressColumn(address.Name, address.Address))];

    private static RemoteAddress[] ToAddresses(AddressColumn[] column) => [.. column.Select(address => new RemoteAddress(address.N, address.A))];

    private static MessageDto ToDto(MessageEntity row) => new(new(row.Id), new(row.AccountId), new(row.FolderId), new(row.ThreadId), row.Uid, row.Subject,
        row.FromAddress is null ? null : new(row.FromName, row.FromAddress), ToAddresses(row.ToSummary), row.ToCount, row.ReceivedAt, row.SentAt,
        row.Size, row.Preview, row.IsSeen, row.IsFlagged, row.IsPinned, row.IsAnswered, row.IsForwarded, row.IsDraft, row.Importance,
        row.HasAttachments, row.InvitationMethod, row.Keywords, row.Files);

    private async Task<FolderEntity> FindFolderAsync(AccountScope scope, FolderId folderId, CancellationToken cancellationToken) =>
        await database.Folders.AsTracking().SingleOrDefaultAsync(row => row.Id == folderId.Value && row.AccountId == scope.AccountId.Value
            && row.Container!.Account!.PrincipalId == scope.PrincipalId.Value, cancellationToken) ?? throw new ResourceNotFoundException("folder");

    private static IReadOnlyList<string> AddressesOf(AddressColumn[] people) => [.. people.Select(person => person.A)];

    private IQueryable<MessageEntity> InScope(PrincipalScope scope) =>
        database.Messages.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<MessageEntity> Of(AccountScope scope, FolderId folderId) =>
        InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value && row.FolderId == folderId.Value);
}
