using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;

namespace Cowlook.Providers.Graph;

/// <summary>Calendars and task lists of one account. They are two services at Microsoft, and the same kind of collection for cowlook.</summary>
/// <param name="events">Null if the operator does not want them.</param>
/// <param name="tasks">Null if the operator does not want them.</param>
internal sealed class MicrosoftCalendars(GraphCalendarProvider? events, GraphTaskProvider? tasks) : ICalendarProvider
{
    private readonly ICalendarProvider[] _all = [.. new ICalendarProvider?[] { events, tasks }.OfType<ICalendarProvider>()];

    public async Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) =>
        await (_all is [var first, ..] ? first.GetInfoAsync(cancellationToken) : throw Missing());

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        var found = new List<RemoteCalendar>();
        foreach (var provider in _all)
        {
            found.AddRange(await provider.ListCalendarsAsync(cancellationToken));
        }

        return found;
    }

    /// <summary>One for both does not exist there. Whoever wants events gets a calendar.</summary>
    public Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken) =>
        ((ICalendarProvider?)(calendar.Contents.HasFlag(CalendarContents.Events) ? events : tasks) ?? throw Missing()).CreateCalendarAsync(calendar, cancellationToken);

    public Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) => Of(calendarKey).UpdateCalendarAsync(calendarKey, patch, cancellationToken);

    public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => Of(calendarKey).DeleteCalendarAsync(calendarKey, cancellationToken);

    public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) =>
        Of(calendarKey).QueryRangeAsync(calendarKey, window, contents, cancellationToken);

    public IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken) => Of(request.CollectionKey).SyncAsync(request, cancellationToken);

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) => Of(collectionKey).FetchAsync(collectionKey, keys, cancellationToken);

    public Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken) => Of(item.CollectionKey).CreateAsync(item, cancellationToken);

    public Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken) => Of(item.Key).UpdateAsync(item, cancellationToken);

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) => Of(item.Key).MoveAsync(item, targetCollectionKey, cancellationToken);

    public Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken) => Of(key).DeleteAsync(key, version, cancellationToken);

    private ICalendarProvider Of(string key) => (tasks?.Owns(key) == true ? tasks : (ICalendarProvider?)events) ?? throw Missing();

    private static ProviderException Missing() => new(ProviderErrorKind.NotSupported, "The operator does not offer this.");
}
