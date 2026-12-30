using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;
using Microsoft.Extensions.Caching.Memory;

namespace Cowlook.Server.Services.Mail;

/// <remarks>
/// The order of a list is kept in memory until one of its folders changes, so that scrolling does not sort again. The rows
/// themselves are read for every answer.
/// </remarks>
internal sealed class MessageListService(
    IMessageRepository messages, IFolderRepository folders, IAccountRepository accounts, IMailboxEngine engine, BodySearch bodies, IMemoryCache cache,
    TimeProvider clock)
    : IMessageListService
{
    private const int MaxPreviews = 100;
    private const int MaxSenders = 5;
    private const int MaxNewsletters = 200;

    /// <summary>A long list grows with every answer, and only its ends help to find the conversation.</summary>
    private const int MaxReferences = 20;
    private static readonly TimeSpan OrderLifetime = TimeSpan.FromMinutes(5);

    public async Task<MessageWindow> QueryAsync(PrincipalScope scope, MessageQuery query, CancellationToken cancellationToken)
    {
        var scoped = await FindFoldersAsync(scope, query.Scope, cancellationToken);
        var order = await GetOrderAsync(scope, query, scoped, cancellationToken);
        var (position, isAnchorFound) = FindPosition(order, query);
        var page = order.Rows.Skip(position).Take(query.Limit).ToArray();
        var rows = await ReadRowsAsync(scope, page, order.IsCollapsed, [.. scoped.Select(folder => folder.Id)], cancellationToken);
        var isComplete = scoped.All(folder => !folder.IsSelectable || folder.Cursor is { IsComplete: true });
        RequestMissing(scope, scoped, rows, isAtEnd: position + page.Length >= order.Rows.Count);

        var sort = query.Sort ?? new();
        var groups = query.GroupBy == "value" ? ValueGroups.Create(order.Rows, sort) : query.GroupBy == "date" && sort.By == "receivedAt"
            ? DateGroups.Create(order.Rows, sort.PinnedFirst, DateGroups.FindZone(query.Zone), Enum.Parse<DayOfWeek>(query.FirstDayOfWeek, ignoreCase: true), clock.GetUtcNow())
            : null;
        return new(order.State, order.Rows.Count, position, isAnchorFound, rows, groups, isComplete, order.WasBodySearched);
    }

    public async Task<NewsletterList> ListNewslettersAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken)
    {
        var account = (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == accountId) ?? throw new ResourceNotFoundException("account");
        return new([.. (await messages.ListNewslettersAsync(account.Scope, MaxNewsletters, cancellationToken))
            .Select(sender => new Newsletter(sender.Address, sender.Name, sender.Count, sender.UnreadCount, sender.LatestAt, sender.LatestId.Value))]);
    }

    public async Task<MessageCounts> CountAsync(PrincipalScope scope, MessageCountRequest request, CancellationToken cancellationToken)
    {
        var known = (await ListFoldersAsync(scope, cancellationToken)).Select(folder => folder.Id).ToHashSet();
        var counts = new List<int?>();
        foreach (var list in request.Lists)
        {
            FolderId[] wanted = [.. (list.Scope.FolderIds ?? []).Select(id => new FolderId(id))];
            counts.Add(wanted.Length != 0 && known.IsSupersetOf(wanted) ? await messages.CountAsync(scope, wanted, ToFilter(list.Filter), cancellationToken) : null);
        }

        return new(counts);
    }

    public async Task<IReadOnlyList<MessageId>> ResolveAsync(PrincipalScope scope, MessageListTarget target, CancellationToken cancellationToken)
    {
        var scoped = await FindFoldersAsync(scope, target.Scope, cancellationToken);
        var order = await GetOrderAsync(scope, new(target.Scope, target.Filter, CollapseThreads: target.CollapseThreads), scoped, cancellationToken);
        if (target.Filter?.IsInBody == true && !order.WasBodySearched)
        {
            // The list on the screen has what the mail server found. Without that it would be another list.
            throw new BackEndUnavailableException("The mail server did not search the messages.");
        }

        var except = (target.Except ?? []).ToHashSet();
        if (!order.IsCollapsed)
        {
            return [.. order.Rows.Select(row => row.Id).Where(id => !except.Contains(id.Value))];
        }

        var threads = order.Rows.Select(row => row.ThreadId).Where(id => !except.Contains(id.Value)).ToArray();
        var places = scoped.Select(folder => folder.Id).ToHashSet();
        return [.. (await messages.ListThreadMembersAsync(scope, threads, cancellationToken)).Where(member => places.Contains(member.FolderId)).Select(member => member.Id)];
    }

    public async Task<IReadOnlyList<MessageSummary>> ListAsync(PrincipalScope scope, IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var found = (await messages.ListAsync(scope, [.. ids.Select(id => new MessageId(id))], cancellationToken)).ToDictionary(message => message.Id.Value);
        return [.. ids.Where(found.ContainsKey).Select(id => found[id].ToSummary())];
    }

    public async Task<MessageDetail?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await messages.FindDetailAsync(scope, new(id), cancellationToken) is not { } detail ? null : new(
            detail.Message.ToSummary(), detail.To.ToAddresses(), detail.Cc.ToAddresses(), detail.Bcc.ToAddresses(), detail.ReplyTo.ToAddresses(),
            detail.Sender is null || detail.Sender.Address.Equals(detail.Message.From?.Address, StringComparison.OrdinalIgnoreCase) ? null : detail.Sender.ToAddress(),
            detail.InternetMessageId, detail.References.Count > MaxReferences ? [detail.References[0], .. detail.References.TakeLast(MaxReferences - 1)] : detail.References, Guid.TryParse(detail.DraftKey?.Split('.')[0], out var draft) ? draft : null);

    public async Task<ThreadResponse?> FindThreadAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var members = await messages.ListThreadMembersAsync(scope, [new(id)], cancellationToken);
        if (members.Count == 0)
        {
            return null;
        }

        var found = await messages.ListAsync(scope, [.. members.Select(member => member.Id)], cancellationToken);
        return new(id, [.. found.OrderBy(message => message.ReceivedAt).ThenBy(message => message.Id.Value).Select(message => message.ToSummary())]);
    }

    private async Task<FolderDto[]> FindFoldersAsync(PrincipalScope scope, MessageScope wanted, CancellationToken cancellationToken)
    {
        var ids = (wanted.FolderIds ?? []).Select(id => new FolderId(id)).ToHashSet();
        var found = (await ListFoldersAsync(scope, cancellationToken)).Where(folder => ids.Contains(folder.Id)).ToArray();
        return ids.Count != 0 && found.Length == ids.Count ? found : throw new ResourceNotFoundException("folder");
    }

    private async Task<IReadOnlyList<FolderDto>> ListFoldersAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await folders.ListAsync(scope, [.. (await accounts.ListAsync(scope, cancellationToken)).Select(account => account.Id)], cancellationToken);

    private async Task<MessageOrder> GetOrderAsync(
        PrincipalScope scope, MessageQuery query, IReadOnlyList<FolderDto> scoped, CancellationToken cancellationToken)
    {
        // Everything the order depends on, and the value of the counter that moves when the messages do.
        var normalized = query with { Position = 0, AnchorId = null, AnchorOffset = 0, Limit = 1, Zone = null, GroupBy = "none" };
        var text = $"{scope.PrincipalId.Value}|{JsonSerializer.Serialize(normalized, CowlookJsonContext.Default.MessageQuery)}|"
            + string.Join('|', scoped.OrderBy(folder => folder.Id.Value).Select(folder => string.Create(CultureInfo.InvariantCulture, $"{folder.Id.Value}:{folder.ContentChange}")));
        var state = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 15)).Replace('+', '-').Replace('/', '_');
        if (cache.TryGetValue((nameof(MessageOrder), state), out MessageOrder? known))
        {
            return known!;
        }

        var sort = query.Sort ?? new();
        var filter = ToFilter(query.Filter);
        var hits = query.Filter is { IsInBody: true, Text: { } words } && filter.Words is not null ? await bodies.FindAsync(scope, scoped, words, cancellationToken) : null;
        var places = await messages.ListPlacesAsync(scope, [.. scoped.Select(folder => folder.Id)], filter with { Hits = hits }, ToKey(sort.By), cancellationToken);
        IEnumerable<MessagePlaceDto> rows = Sort(places, sort);
        if (query.CollapseThreads)
        {
            // The first message of a conversation in the order stands for it. One pinned message pins the whole.
            var pinned = sort.PinnedFirst ? places.Where(place => place.IsPinned).Select(place => place.ThreadId).ToHashSet() : [];
            var latest = Sort(places, sort with { PinnedFirst = false }).DistinctBy(place => place.ThreadId)
                .Select(place => place with { IsPinned = pinned.Contains(place.ThreadId) });
            rows = sort.PinnedFirst ? latest.OrderByDescending(place => place.IsPinned) : latest;
        }

        var order = new MessageOrder(state, [.. rows], query.CollapseThreads, hits is not null);
        if (query.Filter is { IsInBody: true } && hits is null)
        {
            // Another attempt may have more luck.
            return order;
        }

        cache.Set((nameof(MessageOrder), state), order, new MemoryCacheEntryOptions { SlidingExpiration = OrderLifetime });
        return order;
    }

    private static IOrderedEnumerable<MessagePlaceDto> Sort(IEnumerable<MessagePlaceDto> places, MessageSort sort)
    {
        var start = places.OrderByDescending(place => sort.PinnedFirst && place.IsPinned);
        var sorted = (sort.By, sort.Descending) switch
        {
            ("from" or "subject", true) => start.ThenByDescending(place => place.SortText, StringComparer.CurrentCultureIgnoreCase),
            ("from" or "subject", false) => start.ThenBy(place => place.SortText, StringComparer.CurrentCultureIgnoreCase),
            ("size" or "importance", true) => start.ThenByDescending(place => place.SortNumber),
            ("size" or "importance", false) => start.ThenBy(place => place.SortNumber),
            (_, false) => start.ThenBy(place => place.ReceivedAt),
            _ => start
        };
        return sorted.ThenByDescending(place => place.ReceivedAt).ThenByDescending(place => place.Id.Value);
    }

    private static (int Position, bool IsFound) FindPosition(MessageOrder order, MessageQuery query)
    {
        var position = query.Position;
        var isFound = false;
        if (query.AnchorId is { } anchor)
        {
            for (var index = 0; index < order.Rows.Count; index++)
            {
                if ((order.IsCollapsed ? order.Rows[index].ThreadId.Value : order.Rows[index].Id.Value) == anchor)
                {
                    (position, isFound) = (index + query.AnchorOffset, true);
                    break;
                }
            }
        }

        return (Math.Clamp(position, 0, Math.Max(0, order.Rows.Count - 1)), isFound);
    }

    private async Task<IReadOnlyList<MessageRow>> ReadRowsAsync(PrincipalScope scope, IReadOnlyList<MessagePlaceDto> page, bool isCollapsed,
        HashSet<FolderId> scoped, CancellationToken cancellationToken)
    {
        var found = (await messages.ListAsync(scope, [.. page.Select(place => place.Id)], cancellationToken)).ToDictionary(message => message.Id);
        if (!isCollapsed)
        {
            return [.. page.Where(place => found.ContainsKey(place.Id)).Select(place => new MessageRow(place.Id.Value, found[place.Id].ToSummary()))];
        }

        var members = (await messages.ListThreadMembersAsync(scope, [.. page.Select(place => place.ThreadId)], cancellationToken)).ToLookup(member => member.ThreadId);
        return [.. page.Where(place => found.ContainsKey(place.Id)).Select(place => new MessageRow(
            place.ThreadId.Value, found[place.Id].ToSummary(), ToThread([.. members[place.ThreadId]], scoped)))];
    }

    private static ThreadSummary ToThread(IReadOnlyList<ThreadMemberDto> all, HashSet<FolderId> scoped)
    {
        var here = all.Where(member => scoped.Contains(member.FolderId)).OrderByDescending(member => member.ReceivedAt).ToArray();
        return new(here.Length, all.Count, here.Count(member => !member.IsSeen), [.. here.Select(member => member.From).OfType<string>().Distinct().Take(MaxSenders)],
            here.Any(member => member.HasAttachments), here.Any(member => member.HasInvitation), here.Any(member => member.IsFlagged),
            here.Any(member => member.IsPinned), MessageMapping.ToImportance(here.Select(member => member.Importance).DefaultIfEmpty().Max()),
            here.Select(member => member.ReceivedAt).DefaultIfEmpty().Max());
    }

    /// <summary>Fetches in the background what this part of the list lacks. A change event tells when it is there.</summary>
    private void RequestMissing(PrincipalScope scope, IReadOnlyList<FolderDto> scoped, IReadOnlyList<MessageRow> rows, bool isAtEnd)
    {
        foreach (var folder in scoped)
        {
            var account = new AccountScope(scope.PrincipalId, folder.AccountId);
            if (folder is { IsShared: true, Cursor: null, IsSelectable: true } || (isAtEnd && folder.Cursor is { IsComplete: false }))
            {
                engine.RequestOlder(account, folder.Id);
            }

            var ids = rows.Where(row => row.Message.Preview is null && row.Message.FolderId == folder.Id.Value).Select(row => new MessageId(row.Message.Id)).Take(MaxPreviews).ToArray();
            if (ids.Length != 0 && folder.Cursor is { } cursor)
            {
                _ = PreviewReader.ReadAsync(engine, account, folder, cursor, ids);
            }
        }
    }

    private static MessageFilterDto ToFilter(MessageFilter? filter) => filter is null ? new() : new(
        SearchText.ToWords(filter.Text), filter.From, filter.To, filter.Subject, filter.IsUnread, filter.IsFlagged, filter.IsPinned, filter.HasAttachments,
        filter.IsToMe, filter.HasInvitation, filter.IsImportant, filter.Category?.ToLowerInvariant(), filter.After?.ToUniversalTime(), filter.Before?.ToUniversalTime(), filter.MinSize, FileName: filter.FileName);

    private static MessageSortKey ToKey(string by) => by switch
    {
        "from" => MessageSortKey.From,
        "subject" => MessageSortKey.Subject,
        "size" => MessageSortKey.Size,
        "importance" => MessageSortKey.Importance,
        _ => MessageSortKey.ReceivedAt
    };
}
