using Cowlook.Core.Providers;
using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>
/// The calendars and task lists of one account. Both are the same kind of collection; <see cref="RemoteCalendar.Contents"/>
/// says what a collection takes.
/// </summary>
public interface ICalendarProvider : ICollectionProvider
{
    /// <summary>Null if the server lets nobody share.</summary>
    ICalendarSharing? Sharing => null;

    Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken);

    /// <summary>One request for all calendars. It is also the cheap check for changes.</summary>
    Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken);

    /// <exception cref="ProviderException">Kind NotSupported if the server cannot create calendars.</exception>
    Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken);

    Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken);

    /// <summary>Deletes a calendar with everything in it.</summary>
    Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken);

    /// <summary>
    /// Fetches what may touch a window, to fill a view quickly before the first synchronisation. The server may return
    /// too much, for example every series that has not ended.
    /// </summary>
    Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(
        string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken);
}
