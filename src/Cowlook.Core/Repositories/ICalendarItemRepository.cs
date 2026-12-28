using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Core.Repositories;

/// <summary>Events and tasks: the text of every object, and what lists and views need of it.</summary>
public interface ICalendarItemRepository
{
    Task<CalendarObjectDto?> FindAsync(PrincipalScope scope, CalendarItemId id, CancellationToken cancellationToken);

    /// <summary>The copies of one event in all calendars of an account.</summary>
    /// <param name="uid">Shortened by <see cref="UidKey"/>.</param>
    Task<IReadOnlyList<CalendarObjectDto>> FindByUidAsync(AccountScope scope, string uid, CancellationToken cancellationToken);

    /// <summary>Stored occurrences that touch a window. Single events are complete, series only inside of the stored period.</summary>
    /// <param name="localFrom">The window as wall-clock time read as UTC, for whole days and floating times.</param>
    Task<IReadOnlyList<OccurrenceDto>> ListOccurrencesAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, DateTimeOffset localFrom, DateTimeOffset localUntil, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// The events that contain all words, those to come first and the nearest in front. Of a series one occurrence stands for all: the next
    /// one, or the last one if none is to come.
    /// </summary>
    /// <param name="words">Folded.</param>
    /// <param name="localNow">Now as wall-clock time read as UTC, for whole days and floating times.</param>
    Task<IReadOnlyList<OccurrenceDto>> SearchAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars, IReadOnlyList<string> words,
        DateTimeOffset now, DateTimeOffset localNow, int limit, CancellationToken cancellationToken);

    /// <summary>Occurrences with a reminder that start in a period.</summary>
    Task<IReadOnlyList<OccurrenceDto>> ListWithReminderAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>The series that have occurrences in a period, to work them out outside of the stored one.</summary>
    Task<IReadOnlyList<CalendarObjectDto>> ListSeriesAsync(PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars,
        DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskDto>> ListTasksAsync(
        PrincipalScope scope, IReadOnlyCollection<CalendarId> calendars, CancellationToken cancellationToken);

    /// <summary>Everything in a calendar with its text, in the order of the ids.</summary>
    /// <param name="after">The last one of the page before, or null to begin.</param>
    Task<IReadOnlyList<CalendarObjectDto>> ListTextsAsync(AccountScope scope, CalendarId calendarId, CalendarItemId? after, int take, CancellationToken cancellationToken);

    /// <summary>What a synchronisation compares with the server.</summary>
    Task<IReadOnlyList<CachedObjectVersion>> ListVersionsAsync(AccountScope scope, CalendarId calendarId, CancellationToken cancellationToken);

    /// <summary>Series whose stored occurrences end too early, and objects that an older version of the code has read.</summary>
    Task<IReadOnlyList<CalendarObjectDto>> ListOutdatedAsync(
        AccountScope scope, string indexedWith, DateTimeOffset expandedUntil, int limit, CancellationToken cancellationToken);

    /// <summary>Stores objects with everything that was read from them, and removes others.</summary>
    /// <param name="change">The new counter value of the account.</param>
    /// <param name="unlessChangedAfter">
    /// Leaves out what was written after this counter value: a command was faster than the synchronisation. Null for a command itself.
    /// </param>
    Task<AppliedObjectsDto> ApplyAsync(AccountScope scope, CalendarId calendarId, IReadOnlyList<IndexedObjectDto> objects,
        IReadOnlyCollection<string> removedKeys, long change, long? unlessChangedAfter, CancellationToken cancellationToken);

    /// <summary>Forgets one object that the server does not have any more.</summary>
    Task RemoveAsync(AccountScope scope, CalendarItemId id, CancellationToken cancellationToken);

    /// <summary>Series somebody has begun to divide.</summary>
    Task<IReadOnlyList<SplitNote>> ListSplitsAsync(AccountScope scope, CancellationToken cancellationToken);

    Task NoteSplitAsync(AccountScope scope, SplitNote note, CancellationToken cancellationToken);

    /// <summary>Both writes are done, or none is wanted any more.</summary>
    Task ForgetSplitAsync(AccountScope scope, CalendarItemId id, CancellationToken cancellationToken);

    /// <summary>Keeps what exists only in cowlook. It belongs to the UID, so it survives a purge of the cache.</summary>
    Task SetTaskPreferenceAsync(AccountScope scope, CalendarId calendarId, string uid, DateOnly? myDay, double? sortOrder, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Keeps the places of many tasks at once. My Day stays as it is.</summary>
    Task SetTaskOrderAsync(AccountScope scope, IReadOnlyCollection<TaskPlacementDto> places, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>When the newest answer of an attendee that was recorded was written. An older one that is opened later must not win.</summary>
    /// <param name="occurrenceKey">Empty for the event or the whole series.</param>
    Task<DateTimeOffset?> FindReplyTimeAsync(AccountScope scope, string uid, string occurrenceKey, string attendee, CancellationToken cancellationToken);

    Task SetReplyTimeAsync(AccountScope scope, string uid, string occurrenceKey, string attendee, DateTimeOffset writtenAt, CancellationToken cancellationToken);
}
