using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// One calendar at an address, seen as a server that has just this calendar. The file is fetched with the list of calendars and kept
/// until its entries were compared. Calendars that cowlook writes itself take the same way.
/// </summary>
/// <param name="fetchAsync">Gets the version that is known, and gives the file with its version, or null if that is still the one.</param>
internal sealed class WebCalendarProvider(Func<string?, CancellationToken, Task<(byte[] Content, string? Version)?>> fetchAsync, ICalendarFeedReader reader) : ICalendarProvider, IExternalCalendars
{
    private const string Key = "/";
    private const string Extension = ".ics";
    private const string CheckpointName = "web";
    private const int BatchSize = 100;

    private CalendarFeed? _feed;
    private RemoteCalendar? _calendar;

    /// <summary>Of the file that was compared completely, and of the one that is still to be compared.</summary>
    private (string? Compared, string? Fetched) _version;

    public ICalendarProvider Provider => this;

    public Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new CalendarBackEndInfo(new(SchedulingMode.None, SchedulingMode.None), InboundScheduling.Cowlook, [], [], false));

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        if (await fetchAsync(_version.Compared, cancellationToken) is { } answer)
        {
            _feed = reader.Read(answer.Content);
            _version = (null, answer.Version);
            _calendar = new(Key, _feed.Name ?? "", null, _feed.Color, null, CalendarAccess.ReadOnly, CalendarKind.Subscription, CalendarContents.Events,
                CalendarCapabilities.None, new(int.MaxValue, null, null), MarkerOf(_feed));
        }

        return [_calendar!];
    }

    /// <summary>Everything is there at once, so there is nothing to show beforehand.</summary>
    public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteObject>>([]);

    public async IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_feed is not { } feed)
        {
            // The store has lost what it had. The next time the whole file is needed again.
            _version = request.Checkpoint is null ? default : _version;
            yield return new([], [], request.Checkpoint);
            yield break;
        }

        var marker = MarkerOf(feed);
        if (request.CompareAll || request.Checkpoint?.Payload != marker)
        {
            var known = new Dictionary<string, string?>(StringComparer.Ordinal);
            await foreach (var entry in request.Cache.ReadAsync(cancellationToken))
            {
                known[entry.Key] = entry.Version;
            }

            foreach (var batch in feed.Items.Where(item => known.GetValueOrDefault(KeyOf(item)) != item.Version).Chunk(BatchSize))
            {
                yield return new([.. batch.Select(item => new RemoteObject(KeyOf(item), item.Version, PayloadFormat.ICalendar, item.Raw))], [], null);
            }

            yield return new([], [.. known.Keys.Except(feed.Items.Select(KeyOf), StringComparer.Ordinal)], null);
        }

        yield return new([], [], new(CheckpointName, 1, marker));
        _version = (_version.Fetched, null);
        _feed = null;
    }

    public Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) => throw ReadOnly();

    public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) => throw ReadOnly();

    public Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken) => throw ReadOnly();

    /// <summary>The client belongs to everybody.</summary>
    public void Dispose()
    {
    }

    private static ProviderException ReadOnly() => new(ProviderErrorKind.NotSupported, "A calendar from the web is read-only.");

    private static string KeyOf(CalendarFeedItem item) => Key + item.Name + Extension;

    private static string MarkerOf(CalendarFeed feed)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var item in feed.Items)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(item.Name + item.Version));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..32];
    }
}
