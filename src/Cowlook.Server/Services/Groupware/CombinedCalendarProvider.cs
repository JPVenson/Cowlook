using System.Collections.Concurrent;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// The calendars at the account's own server together with those the person has added from elsewhere. Everything behind it, the
/// synchronisation as well as every write, sees one list of calendars and does not care where each of them is.
/// </summary>
internal sealed partial class CombinedCalendarProvider(
    AccountScope account, ICalendarProvider own, CalendarSourceOpener opener, ICalendarObjectParser parser, IServiceScopeFactory scopes, TimeProvider clock, ILogger logger)
    : ICalendarProvider, IDisposable
{
    private readonly ConcurrentDictionary<Guid, CalendarSource> _sources = new();

    /// <summary>Only at the own server there are colleagues.</summary>
    public ICalendarSharing? Sharing => own.Sharing;

    public Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) => own.GetInfoAsync(cancellationToken);

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        var calendars = await own.ListCalendarsAsync(cancellationToken);
        var (sources, stored) = await ReadStoreAsync(cancellationToken);
        foreach (var gone in _sources.Keys.Except(sources.Select(source => source.Id)).ToList())
        {
            // Not disposed, because somebody may still read there. Its connections end by themselves.
            _sources.TryRemove(gone, out _);
        }

        // One that is slow does not make the others wait behind it.
        var added = await Task.WhenAll(sources.Select(source => SourceOf(source.Id).ListAsync(source, [.. stored[source.Id]], cancellationToken)));
        return [.. calendars, .. added.SelectMany(list => list)];
    }

    /// <summary>New calendars are made at the own server.</summary>
    public Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken) => own.CreateCalendarAsync(calendar, cancellationToken);

    public Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) =>
        own.UpdateCalendarAsync(OnlyOwn(calendarKey), patch, cancellationToken);

    public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => own.DeleteCalendarAsync(OnlyOwn(calendarKey), cancellationToken);

    public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(calendarKey) is { } id
            ? SourceOf(id).QueryRangeAsync(calendarKey, window, contents, cancellationToken)
            : own.QueryRangeAsync(calendarKey, window, contents, cancellationToken);

    public IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(request.CollectionKey) is { } id ? SourceOf(id).SyncAsync(request, cancellationToken) : own.SyncAsync(request, cancellationToken);

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(collectionKey) is not { } id
            ? own.FetchAsync(collectionKey, keys, cancellationToken)
            : UseAsync(id, async (source, provider) =>
            {
                var result = await provider.FetchAsync(CalendarSourceKey.InnerOf(collectionKey), [.. keys.Select(CalendarSourceKey.InnerOf)], cancellationToken);
                return new ObjectFetchResult([.. result.Objects.Select(source.Outward)], [.. result.MissingKeys.Select(key => CalendarSourceKey.PrefixOf(id) + key)]);
            }, cancellationToken);

    public Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(item.CollectionKey) is not { } id
            ? own.CreateAsync(item, cancellationToken)
            : WriteAsync(id, provider => provider.CreateAsync(item with { CollectionKey = CalendarSourceKey.InnerOf(item.CollectionKey) }, cancellationToken), cancellationToken);

    public Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(item.Key) is not { } id
            ? own.UpdateAsync(item, cancellationToken)
            : WriteAsync(id, provider => provider.UpdateAsync(item with { Key = CalendarSourceKey.InnerOf(item.Key) }, cancellationToken), cancellationToken);

    public Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken) =>
        CalendarSourceKey.FindSource(key) is not { } id
            ? own.DeleteAsync(key, version, cancellationToken)
            : WriteAsync(id, provider => provider.DeleteAsync(CalendarSourceKey.InnerOf(key), version, cancellationToken), cancellationToken);

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken)
    {
        var (from, to) = (CalendarSourceKey.FindSource(item.Key), CalendarSourceKey.FindSource(targetCollectionKey));
        return from != to ? CarryAsync(item, targetCollectionKey, cancellationToken)
            : from is not { } id ? own.MoveAsync(item, targetCollectionKey, cancellationToken)
            : WriteAsync(id, provider => provider.MoveAsync(item with { Key = CalendarSourceKey.InnerOf(item.Key) }, CalendarSourceKey.InnerOf(targetCollectionKey), cancellationToken), cancellationToken);
    }

    public void Dispose()
    {
        foreach (var source in _sources.Values)
        {
            source.Dispose();
        }
    }

    /// <summary>
    /// From one server to another there is only making a copy and deleting the original. The copy comes first, so that nothing is lost
    /// if the way is interrupted, and it goes again if the original has changed meanwhile.
    /// </summary>
    private async Task<WriteResult> CarryAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken)
    {
        if (parser.Parse(item.Raw, ParseLimits.Stored).Events.Any(part => part.Attendees.Count != 0))
        {
            throw new ProviderException(ProviderErrorKind.NotSupported, "A meeting cannot go to another server, because this one would cancel it.");
        }

        var nameStart = item.Key.LastIndexOf('/') + 1;
        var found = await FetchAsync(item.Key[..nameStart], [item.Key], cancellationToken);
        if (found.Objects is not [var current])
        {
            return new(WriteOutcome.Gone, null);
        }

        if (current.Version != item.Version || item.Version is not { } version)
        {
            return new(WriteOutcome.Conflict, current);
        }

        var name = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(item.Key[nameStart..]));
        var copy = await CreateAsync(new(targetCollectionKey, name, item.Format, item.Raw), cancellationToken);
        if (copy is not { Outcome: WriteOutcome.Applied, Current: { } made })
        {
            return copy;
        }

        // If this throws, nobody knows whether the original is still there. Then the copy stays: twice is better than not at all.
        var deleted = await DeleteAsync(item.Key, version, cancellationToken);
        if (deleted.Outcome is WriteOutcome.Applied or WriteOutcome.Gone)
        {
            return copy;
        }

        if (made.Version is { } madeVersion)
        {
            await DeleteAsync(made.Key, madeVersion, cancellationToken);
        }

        return deleted;
    }

    private static string OnlyOwn(string calendarKey) => CalendarSourceKey.FindSource(calendarKey) is null
        ? calendarKey
        : throw new ProviderException(ProviderErrorKind.NotSupported, "Calendars of another server are managed there.");

    private CalendarSource SourceOf(Guid id) => _sources.GetOrAdd(id, key => new(key, opener, SaveStateAsync, clock, logger));

    private Task<WriteResult> WriteAsync(Guid id, Func<ICalendarProvider, Task<WriteResult>> write, CancellationToken cancellationToken) => UseAsync(id, async (source, provider) =>
    {
        var result = await write(provider);
        return result.Current is { } current ? result with { Current = source.Outward(current) } : result;
    }, cancellationToken);

    private async Task<T> UseAsync<T>(Guid id, Func<CalendarSource, ICalendarProvider, Task<T>> work, CancellationToken cancellationToken)
    {
        var row = (await ReadStoreAsync(cancellationToken)).Sources.FirstOrDefault(source => source.Id == id)
            ?? throw new ProviderException(ProviderErrorKind.NotFound, "The source was removed.");
        var source = SourceOf(id);
        return await source.UseAsync(row, provider => work(source, provider), cancellationToken);
    }

    /// <summary>The sources of the account, and the calendars the store has of each.</summary>
    private async Task<(IReadOnlyList<CalendarSourceDto> Sources, ILookup<Guid?, RemoteCalendar> Stored)> ReadStoreAsync(CancellationToken cancellationToken)
    {
        await using var scope = Open();
        var principal = new PrincipalScope(account.PrincipalId);
        var sources = (await scope.ServiceProvider.GetRequiredService<ICalendarSourceRepository>().ListAsync(principal, cancellationToken)).Where(source => source.Account == account).ToList();
        var calendars = sources.Count == 0 ? [] : await scope.ServiceProvider.GetRequiredService<ICalendarRepository>().ListAsync(principal, cancellationToken);
        return (sources, calendars.Where(calendar => calendar.AccountId == account.AccountId).Select(calendar => calendar.Listed).ToLookup(listed => CalendarSourceKey.FindSource(listed.RemoteKey),
            listed => new RemoteCalendar(listed.RemoteKey, listed.Name, listed.Description, listed.Color, listed.OwnerAddress, listed.Access, listed.Kind, listed.Contents,
                listed.Capabilities, new(int.MaxValue, null, null), null)));
    }

    private async Task SaveStateAsync(CalendarSourceDto source, CalendarSourceStateDto state)
    {
        await using var scope = Open();
        var repository = scope.ServiceProvider.GetRequiredService<ICalendarSourceRepository>();
        if (state.Problem == source.State.Problem)
        {
            await repository.SetStateAsync(account, source.Id, source.ProtectedAccess, state, CancellationToken.None);
            return;
        }

        if (state.Problem is { } problem)
        {
            LogFailure(source.Id, problem);
        }

        // Somebody who looks at the calendar sees that it is out of date, or that it works again.
        await scope.ServiceProvider.GetRequiredService<GroupwareStore>().ChangeAsync(
            account, StateTypes.Calendar, null, _ => repository.SetStateAsync(account, source.Id, source.ProtectedAccess, state, CancellationToken.None), CancellationToken.None);
    }

    private AsyncServiceScope Open()
    {
        var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        return scope;
    }

    [LoggerMessage(725, LogLevel.Warning, "The calendar source {SourceId} cannot be read: {Problem}")]
    private partial void LogFailure(Guid sourceId, string problem);
}
