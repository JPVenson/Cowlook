using System.Linq.Expressions;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CalendarItemRepository(CowlookDbContext database) : ICalendarItemRepository
{
    /// <summary>Series are expanded for a period that moves with today. Within this distance nothing is written again.</summary>
    private static readonly TimeSpan SamePeriod = TimeSpan.FromDays(31);

    private static readonly Expression<Func<CalendarObjectEntity, CalendarObjectDto>> ToObject = row => new CalendarObjectDto(
        new CalendarItemId(row.Id), new AccountId(row.AccountId), new CalendarId(row.CalendarId), row.RemoteKey, row.RemoteVersion, row.Raw, row.Uid,
        row.IsTask, row.Change);

    public Task<CalendarObjectDto?> FindAsync(PrincipalScope scope, CalendarItemId id, CancellationToken cancellationToken) =>
        InScope(scope).Where(row => row.Id == id.Value).Select(ToObject).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CalendarObjectDto>> FindByUidAsync(AccountScope scope, string uid, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.Uid == uid).OrderBy(row => row.Id).Select(ToObject).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<OccurrenceDto>> ListOccurrencesAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, DateTimeOffset localFrom, DateTimeOffset localUntil, int limit, CancellationToken cancellationToken)
    {
        (from, until, localFrom, localUntil) = (from.ToUniversalTime(), until.ToUniversalTime(), localFrom.ToUniversalTime(), localUntil.ToUniversalTime());
        return await ListAsync(scope, OccurrencesOf(scope, calendars).Where(row =>
            (!row.IsLocal && row.StartsAt < until && (row.EndsAt > from || row.StartsAt >= from))
            || (row.IsLocal && row.StartsAt < localUntil && (row.EndsAt > localFrom || row.StartsAt >= localFrom)))
            .OrderBy(row => row.StartsAt).ThenBy(row => row.EndsAt).ThenBy(row => row.ObjectId).Take(limit), cancellationToken);
    }

    public async Task<IReadOnlyList<OccurrenceDto>> SearchAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars, IReadOnlyList<string> words,
        DateTimeOffset now, DateTimeOffset localNow, int limit, CancellationToken cancellationToken)
    {
        (now, localNow) = (now.ToUniversalTime(), localNow.ToUniversalTime());
        var rows = words.Aggregate(OccurrencesOf(scope, calendars), (rows, word) => rows.Where(row => row.Item!.SearchText!.Contains(word)));

        // Without a next start it is over. The database sorts these behind all others, and the latest of them comes first.
        var found = await rows.GroupBy(row => row.ObjectId).Select(group => new
        {
            Id = group.Key,
            Next = group.Min(row => row.EndsAt > (row.IsLocal ? localNow : now) ? row.StartsAt : (DateTimeOffset?)null),
            Last = group.Max(row => row.StartsAt)
        }).OrderBy(item => item.Next).ThenByDescending(item => item.Last).ThenBy(item => item.Id).Take(limit).ToArrayAsync(cancellationToken);

        var starts = found.ToDictionary(item => new CalendarItemId(item.Id), item => item.Next ?? item.Last);
        var (ids, times) = (found.Select(item => item.Id).ToArray(), starts.Values.Distinct().ToArray());
        var occurrences = await ListAsync(scope, rows.Where(row => ids.Contains(row.ObjectId) && times.Contains(row.StartsAt)), cancellationToken);
        var byId = occurrences.Where(row => row.Start.Coarse == starts[row.ItemId]).GroupBy(row => row.ItemId).ToDictionary(group => group.Key, group => group.First());
        return [.. found.Select(item => byId.GetValueOrDefault(new(item.Id))).OfType<OccurrenceDto>()];
    }

    public async Task<IReadOnlyList<OccurrenceDto>> ListWithReminderAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        (from, until) = (from.ToUniversalTime(), until.ToUniversalTime());
        return await ListAsync(scope, OccurrencesOf(scope, calendars).Where(row => row.HasReminder && row.StartsAt < until && row.EndsAt >= from), cancellationToken);
    }

    public async Task<IReadOnlyList<CalendarObjectDto>> ListSeriesAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken)
    {
        (from, until) = (from.ToUniversalTime().AddDays(-1), until.ToUniversalTime().AddDays(1));
        var ids = calendars.Select(id => id.Value).ToArray();
        return await InScope(scope).Where(row => ids.Contains(row.CalendarId) && row.IsRecurring && !row.IsTask && row.FirstStart < until
            && (row.SeriesEnd == null || row.SeriesEnd > from)).Select(ToObject).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TaskDto>> ListTasksAsync(
        PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars, CancellationToken cancellationToken)
    {
        var ids = calendars.Select(id => id.Value).ToArray();
        var tasks = await database.CalendarItems
            .Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.Object!.IsTask && ids.Contains(row.Object.CalendarId))
            .Select(row => new { row.ObjectId, row.AccountId, row.Object!.CalendarId, row.Object.Uid, row.ItemKey, row.Object.IsRecurring, row.Summary, row.Object.Change })
            .ToArrayAsync(cancellationToken);
        var preferences = await database.TaskPreferences
            .Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && ids.Contains(row.CalendarId)).AsNoTracking()
            .ToDictionaryAsync(row => (row.CalendarId, row.Uid), cancellationToken);
        return [.. tasks.Select(row =>
        {
            var preference = row.Uid is null ? null : preferences.GetValueOrDefault((row.CalendarId, row.Uid));
            return new TaskDto(new(row.ObjectId), new(row.AccountId), new(row.CalendarId), row.Uid, row.ItemKey, row.IsRecurring, row.Summary, row.Change,
                preference?.MyDay, preference?.SortOrder);
        })];
    }

    public async Task<IReadOnlyList<CalendarObjectDto>> ListTextsAsync(AccountScope scope, CalendarId calendarId, CalendarItemId? after, int take, CancellationToken cancellationToken)
    {
        var rows = Of(scope).Where(row => row.CalendarId == calendarId.Value);
        rows = after is { } last ? rows.Where(row => row.Id > last.Value) : rows;
        return await rows.OrderBy(row => row.Id).Take(take).Select(ToObject).ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CachedObjectVersion>> ListVersionsAsync(
        AccountScope scope, CalendarId calendarId, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.CalendarId == calendarId.Value)
            .Select(row => new CachedObjectVersion(row.RemoteKey, row.RemoteVersion)).ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<CalendarObjectDto>> ListOutdatedAsync(
        AccountScope scope, string indexedWith, DateTimeOffset expandedUntil, int limit, CancellationToken cancellationToken)
    {
        expandedUntil = expandedUntil.ToUniversalTime();
        return await Of(scope).Where(row => row.IndexedWith != indexedWith
                || (row.ExpandedUntil < expandedUntil && (row.SeriesEnd == null || row.SeriesEnd > row.ExpandedUntil)))
            .OrderBy(row => row.Id).Take(limit).Select(ToObject).ToArrayAsync(cancellationToken);
    }

    public async Task<AppliedObjectsDto> ApplyAsync(AccountScope scope, CalendarId calendarId, IReadOnlyList<IndexedObjectDto> objects,
        IReadOnlyCollection<string> removedKeys, long change, long? unlessChangedAfter, CancellationToken cancellationToken)
    {
        if (!await database.Calendars.AnyAsync(row => row.Id == calendarId.Value && row.AccountId == scope.AccountId.Value
            && row.Account!.PrincipalId == scope.PrincipalId.Value, cancellationToken))
        {
            throw new ResourceNotFoundException("calendar");
        }

        var keys = objects.Select(item => item.RemoteKey).Concat(removedKeys).ToArray();
        var ids = objects.Where(item => item.Id is not null).Select(item => item.Id!.Value.Value).ToArray();
        var known = await Of(scope).Where(row => (row.CalendarId == calendarId.Value && keys.Contains(row.RemoteKey)) || ids.Contains(row.Id))
            .AsTracking().ToListAsync(cancellationToken);
        var skipped = unlessChangedAfter is { } limit ? known.Where(row => row.Change > limit).ToHashSet() : [];
        var (hasEvents, hasTasks) = (false, false);
        var gone = new HashSet<Guid>();
        var rewritten = new HashSet<Guid>();
        var removed = removedKeys.ToHashSet(StringComparer.Ordinal);
        foreach (var row in known.Where(row => removed.Contains(row.RemoteKey) && row.CalendarId == calendarId.Value && !skipped.Contains(row)))
        {
            gone.Add(row.Id);
            Note(row.IsTask);
        }

        var fresh = new List<CalendarItemEntity>();
        var occurrences = new List<CalendarOccurrenceEntity>();
        foreach (var item in objects.DistinctBy(item => item.RemoteKey, StringComparer.Ordinal))
        {
            var byKey = known.Find(row => row.CalendarId == calendarId.Value && row.RemoteKey == item.RemoteKey);
            var row = item.Id is { } id ? known.Find(row => row.Id == id.Value) : byKey;
            if (row is not null && skipped.Contains(row))
            {
                continue;
            }

            if (byKey is not null && byKey != row)
            {
                // The synchronisation was faster than the command that made this object, and gave it an id of its own.
                gone.Add(byKey.Id);
            }

            if (row is not null && row.CalendarId == calendarId.Value && row.RemoteKey == item.RemoteKey && row.Raw == item.Raw
                && row.IndexedWith == item.IndexedWith && IsSamePeriod(row.ExpandedUntil, item.ExpandedUntil))
            {
                row.RemoteVersion = item.RemoteVersion;
                continue;
            }

            if (row is null)
            {
                row = new()
                {
                    AccountId = scope.AccountId.Value, Id = item.Id?.Value ?? Guid.CreateVersion7(), CalendarId = calendarId.Value,
                    RemoteKey = item.RemoteKey, Raw = item.Raw, IndexedWith = item.IndexedWith
                };
                database.CalendarObjects.Add(row);
            }
            else
            {
                rewritten.Add(row.Id);
                Note(row.IsTask);
            }

            Set(row, calendarId, item, change);
            Note(item.IsTask);
            fresh.AddRange(item.Items.Select(part => new CalendarItemEntity
            {
                AccountId = row.AccountId, ObjectId = row.Id, ItemKey = part.Key, Summary = part.Summary, SearchText = part.SearchText
            }));
            occurrences.AddRange(item.Occurrences.Select(part => ToEntity(row, part)));
        }

        // Before the new rows, which may have the same keys. The occurrences go with their items.
        await Of(scope).Where(row => gone.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        foreach (var row in known.Where(row => gone.Contains(row.Id)))
        {
            database.Entry(row).State = EntityState.Detached;
        }

        await database.CalendarItems.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value
            && rewritten.Contains(row.ObjectId)).ExecuteDeleteAsync(cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        database.CalendarItems.AddRange(fresh);
        database.CalendarOccurrences.AddRange(occurrences);
        await database.SaveChangesAsync(cancellationToken);
        return new(hasEvents, hasTasks, skipped.Count != 0);

        void Note(bool isTask) => (hasEvents, hasTasks) = (hasEvents || !isTask, hasTasks || isTask);
    }

    public Task RemoveAsync(AccountScope scope, CalendarItemId id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id.Value).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<SplitNote>> ListSplitsAsync(AccountScope scope, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.SplitKey != null && row.SplitInto != null).Select(row => new SplitNote(new CalendarItemId(row.Id), row.SplitKey!, row.SplitInto!.Value)).ToArrayAsync(cancellationToken);

    public Task NoteSplitAsync(AccountScope scope, SplitNote note, CancellationToken cancellationToken) => Of(scope).Where(row => row.Id == note.Id.Value)
        .ExecuteUpdateAsync(set => set.SetProperty(row => row.SplitKey, note.OccurrenceKey).SetProperty(row => row.SplitInto, note.Following), cancellationToken);

    public Task ForgetSplitAsync(AccountScope scope, CalendarItemId id, CancellationToken cancellationToken) => Of(scope).Where(row => row.Id == id.Value)
        .ExecuteUpdateAsync(set => set.SetProperty(row => row.SplitKey, (string?)null).SetProperty(row => row.SplitInto, (Guid?)null), cancellationToken);

    public async Task SetTaskPreferenceAsync(AccountScope scope, CalendarId calendarId, string uid, DateOnly? myDay, double? sortOrder, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var row = await database.TaskPreferences.AsTracking().SingleOrDefaultAsync(row => row.AccountId == scope.AccountId.Value
            && row.Account!.PrincipalId == scope.PrincipalId.Value && row.CalendarId == calendarId.Value && row.Uid == uid, cancellationToken);
        if (row is null)
        {
            if (!await database.Calendars.AnyAsync(row => row.Id == calendarId.Value && row.AccountId == scope.AccountId.Value
                && row.Account!.PrincipalId == scope.PrincipalId.Value, cancellationToken))
            {
                throw new ResourceNotFoundException("calendar");
            }

            database.TaskPreferences.Add(row = new() { AccountId = scope.AccountId.Value, CalendarId = calendarId.Value, Uid = uid });
        }

        (row.MyDay, row.SortOrder, row.UpdatedAt) = (myDay, sortOrder, now.ToUniversalTime());
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task SetTaskOrderAsync(AccountScope scope, IReadOnlyCollection<TaskPlacementDto> places, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var calendars = places.Select(place => place.CalendarId.Value).Distinct().ToArray();
        if (await database.Calendars.CountAsync(row => calendars.Contains(row.Id) && row.AccountId == scope.AccountId.Value
            && row.Account!.PrincipalId == scope.PrincipalId.Value, cancellationToken) != calendars.Length)
        {
            throw new ResourceNotFoundException("calendar");
        }

        var uids = places.Select(place => place.Uid).ToArray();
        var known = await database.TaskPreferences.AsTracking().Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value
            && calendars.Contains(row.CalendarId) && uids.Contains(row.Uid)).ToDictionaryAsync(row => (row.CalendarId, row.Uid), cancellationToken);
        foreach (var place in places)
        {
            var key = (place.CalendarId.Value, place.Uid);
            if (!known.TryGetValue(key, out var row))
            {
                database.TaskPreferences.Add(row = known[key] = new() { AccountId = scope.AccountId.Value, CalendarId = place.CalendarId.Value, Uid = place.Uid });
            }

            (row.SortOrder, row.UpdatedAt) = (place.SortOrder, now.ToUniversalTime());
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<DateTimeOffset?> FindReplyTimeAsync(
        AccountScope scope, string uid, string occurrenceKey, string attendee, CancellationToken cancellationToken) =>
        RepliesOf(scope, uid, occurrenceKey, attendee).Select(row => (DateTimeOffset?)row.WrittenAt).SingleOrDefaultAsync(cancellationToken);

    public async Task SetReplyTimeAsync(
        AccountScope scope, string uid, string occurrenceKey, string attendee, DateTimeOffset writtenAt, CancellationToken cancellationToken)
    {
        var row = await RepliesOf(scope, uid, occurrenceKey, attendee).AsTracking().SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            if (!await database.Accounts.AnyAsync(row => row.Id == scope.AccountId.Value && row.PrincipalId == scope.PrincipalId.Value, cancellationToken))
            {
                throw new ResourceNotFoundException("account");
            }

            database.AttendeeReplies.Add(row = new() { AccountId = scope.AccountId.Value, Uid = uid, OccurrenceKey = occurrenceKey, Attendee = attendee });
        }

        row.WrittenAt = writtenAt.ToUniversalTime();
        await database.SaveChangesAsync(cancellationToken);
    }

    private static bool IsSamePeriod(DateTimeOffset? left, DateTimeOffset? right) =>
        left is null || right is null ? left == right : (left.Value - right.Value).Duration() < SamePeriod;

    private static void Set(CalendarObjectEntity row, CalendarId calendarId, IndexedObjectDto item, long change)
    {
        (row.CalendarId, row.RemoteKey, row.RemoteVersion, row.Raw, row.Uid, row.IsTask) =
            (calendarId.Value, item.RemoteKey, item.RemoteVersion, item.Raw, item.Uid, item.IsTask);
        (row.Status, row.IsRecurring, row.FirstStart, row.SeriesEnd, row.ExpandedUntil, row.IndexedWith, row.Change) =
            (item.Status, item.IsRecurring, item.FirstStart, item.SeriesEnd, item.ExpandedUntil, item.IndexedWith, change);
    }

    private static CalendarOccurrenceEntity ToEntity(CalendarObjectEntity row, IndexedOccurrenceDto item) => new()
    {
        AccountId = row.AccountId,
        ObjectId = row.Id,
        OccurrenceKey = item.Key,
        ItemKey = item.ItemKey,
        CalendarId = row.CalendarId,
        Kind = item.Start.Kind,
        IsLocal = item.Start.IsLocal,
        StartsAt = item.Start.Coarse,
        EndsAt = item.End.Coarse,
        StartLocal = item.Start.Local,
        EndLocal = item.End.Local,
        StartZone = item.Start.Zone,
        EndZone = item.End.Zone,
        SourceZone = item.Start.SourceZone,
        HasReminder = item.HasReminder
    };

    private async Task<IReadOnlyList<OccurrenceDto>> ListAsync(
        PrincipalScope scope, IQueryable<CalendarOccurrenceEntity> query, CancellationToken cancellationToken)
    {
        // The summary of a series is the same for all its occurrences, so it is read once.
        var rows = await query.AsNoTracking().ToArrayAsync(cancellationToken);
        var objects = rows.Select(row => row.ObjectId).Distinct().ToArray();
        var items = await database.CalendarItems.Where(item => item.Account!.PrincipalId == scope.PrincipalId.Value && objects.Contains(item.ObjectId))
            .Select(item => new { item.ObjectId, item.ItemKey, item.Summary, item.Object!.IsRecurring, item.Object.Uid, item.Object.Change })
            .ToArrayAsync(cancellationToken);
        var byKey = items.ToDictionary(item => (item.ObjectId, item.ItemKey));
        return [.. rows.Where(row => byKey.ContainsKey((row.ObjectId, row.ItemKey))).Select(row =>
        {
            var item = byKey[(row.ObjectId, row.ItemKey)];
            return new OccurrenceDto(new(row.ObjectId), new(row.AccountId), new(row.CalendarId), item.Uid, row.OccurrenceKey, row.ItemKey,
                new(row.Kind, row.StartLocal, row.StartZone, row.StartsAt, row.SourceZone), new(row.Kind, row.EndLocal, row.EndZone, row.EndsAt, null),
                item.IsRecurring, item.Summary, item.Change);
        })];
    }

    private IQueryable<AttendeeReplyEntity> RepliesOf(AccountScope scope, string uid, string occurrenceKey, string attendee) =>
        database.AttendeeReplies.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value
            && row.Uid == uid && row.OccurrenceKey == occurrenceKey && row.Attendee == attendee);

    private IQueryable<CalendarObjectEntity> InScope(PrincipalScope scope) =>
        database.CalendarObjects.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<CalendarObjectEntity> Of(AccountScope scope) =>
        InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value);

    private IQueryable<CalendarOccurrenceEntity> OccurrencesOf(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars)
    {
        var ids = calendars.Select(id => id.Value).ToArray();
        return database.CalendarOccurrences.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && ids.Contains(row.CalendarId));
    }
}
