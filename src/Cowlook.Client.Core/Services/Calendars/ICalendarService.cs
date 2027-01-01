using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>
/// The calendars and what happens in them. A change is on the screen at once and taken back if the calendar server refuses it
/// (specs/ui-05, section 7.8).
/// </summary>
public interface ICalendarService
{
    event Action? Changed;

    /// <summary>IANA id of the zone every time is shown in.</summary>
    string Zone { get; }

    /// <summary>In the display zone.</summary>
    DateTime Now { get; }
    DateOnly Today { get; }

    /// <summary>Every calendar that can hold events, in display order.</summary>
    IReadOnlyList<CalendarSummary> Calendars { get; }

    /// <summary>The accounts that have calendars, and how their server is doing.</summary>
    IReadOnlyList<CalendarAccountStatus> Accounts { get; }

    /// <summary>The account whose colleagues share calendars, or null.</summary>
    Guid? SharingAccount => Accounts.FirstOrDefault(account => account.CanOpenShared)?.AccountId;

    /// <summary>Where calendars come from that are not at the own server, and how the last look at each went.</summary>
    IReadOnlyList<CalendarSourceSummary> Sources { get; }

    /// <summary>False until the list of calendars is there.</summary>
    bool HasCalendars { get; }

    /// <summary>The list of calendars could not be read or changed.</summary>
    bool HasListError { get; }

    /// <summary>Where new events belong. Null if no calendar can be written.</summary>
    CalendarSummary? DefaultCalendar { get; }

    /// <summary>What the page of the calendar shows of <see cref="Items"/>. It stays while somebody goes somewhere else.</summary>
    EventFilter Filter { get; set; }

    /// <summary>What happens on the days that are shown, in the calendars that are visible, in the order of time.</summary>
    IReadOnlyList<CalendarItem> Items { get; }

    /// <summary>Some of the days are being read, or the calendar server is asked for news.</summary>
    bool IsLoading { get; }

    /// <summary>Some of the days could not be read. What is known of them stays.</summary>
    bool HasReadError { get; }

    /// <summary>There is more than cowlook shows.</summary>
    bool IsTruncated { get; }

    /// <summary>What the next form for a new event begins with. Whoever opens the form takes it away.</summary>
    EventSeed? Seed { get; set; }

    /// <summary>Reads the list of calendars, unless it is there.</summary>
    Task OpenAsync();

    /// <summary>Reads what is missing of these days. Everything that was read before is there at once.</summary>
    /// <param name="before">The first day that is not shown any more.</param>
    Task ShowAsync(DateOnly start, DateOnly before);

    /// <summary>Reads other days without showing them, for the calendars that are visible. The screen stays as it is.</summary>
    /// <param name="before">The first day that does not belong to them.</param>
    Task<CalendarRange> ReadRangeAsync(DateOnly start, DateOnly before);

    /// <summary>Reads the days on the screen again.</summary>
    Task ReloadAsync();

    /// <summary>Asks the calendar server now instead of within the next minute.</summary>
    /// <returns>False if it could not be reached.</returns>
    Task<bool> SynchroniseAsync();

    Task SetVisibleAsync(Guid calendarId, bool isVisible);

    /// <summary>Hides all others.</summary>
    Task ShowOnlyAsync(Guid calendarId);

    /// <param name="request">Applied at once and taken back on an error.</param>
    Task<bool> ChangeCalendarAsync(Guid calendarId, CalendarChangeRequest request);

    /// <param name="offset">-1 for one place up, 1 for one down.</param>
    Task MoveCalendarAsync(Guid calendarId, int offset);

    /// <param name="accountId">Null for the own one.</param>
    Task<bool> CreateCalendarAsync(string name, string? color, Guid? accountId = null);

    Task<bool> DeleteCalendarAsync(Guid calendarId);

    /// <summary>Puts the events of files into a calendar.</summary>
    /// <param name="progressed">Told how far it is, as often as that is known.</param>
    /// <returns>What became of the events. The problem is one as for <see cref="AddSourceAsync"/>.</returns>
    Task<ImportOutcome> ImportAsync(Guid calendarId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed);

    /// <summary>Where the browser gets a calendar with its events and tasks as a file.</summary>
    string GetExportAddress(Guid calendarId);

    /// <returns>Whether others can read the calendar without signing in, or null without an answer.</returns>
    Task<CalendarPublication?> GetPublicationAsync(Guid calendarId);

    /// <summary>Publishes a calendar, or changes how it is published.</summary>
    /// <returns>Null if that did not work.</returns>
    Task<CalendarPublication?> PublishAsync(Guid calendarId, CalendarPublicationRequest request);

    /// <returns>Whether it worked.</returns>
    Task<bool> WithdrawAsync(Guid calendarId);

    /// <summary>Where the browser gets a file that lies inside of an event.</summary>
    string GetFileAddress(Guid eventId, string fileId);

    /// <summary>Adds calendars from the web or from another server. The server reads them once first, which can take a while.</summary>
    /// <param name="id">The same for every attempt of the same wish.</param>
    /// <param name="kind"><c>web</c> or <c>server</c>.</param>
    /// <returns>A constant of <see cref="ProblemCodes"/>, <see cref="EventResult.NoAnswer"/>, or null if all went well.</returns>
    Task<string?> AddSourceAsync(Guid id, string kind, string address, string? name, string? userName, string? password);

    /// <summary>Adds a calendar cowlook writes itself.</summary>
    /// <param name="kind"><c>holidays</c> or <c>birthdays</c>.</param>
    /// <param name="region">For holidays: the id of one of the <see cref="HolidayRegions"/>.</param>
    /// <param name="language">In which the days are named.</param>
    /// <returns>As for <see cref="AddSourceAsync"/>.</returns>
    Task<string?> AddOwnSourceAsync(Guid id, string kind, string region, string name, string language);

    /// <param name="request">A new address, or a new password.</param>
    /// <returns>As for <see cref="AddSourceAsync"/>.</returns>
    Task<string?> ChangeSourceAsync(Guid sourceId, CalendarSourceChangeRequest request);

    /// <summary>Takes a source away with all its calendars. Nothing changes where they come from.</summary>
    Task<bool> RemoveSourceAsync(Guid sourceId);

    CalendarSummary? FindCalendar(Guid calendarId);

    /// <summary>Everything about an event, an occurrence, or a series if the key is null.</summary>
    /// <returns>Null if it is gone or cannot be read.</returns>
    Task<EventDetail?> GetAsync(Guid eventId, string? occurrenceKey);

    Task<EventResult> CreateAsync(Guid eventId, Guid calendarId, EventDraft draft);

    /// <summary>Stores what the form for an existing event says.</summary>
    /// <param name="exceptions">What happens to occurrences that differ: <c>fail</c>, <c>shift</c> or <c>drop</c>.</param>
    /// <param name="overwrites">Applies the change even if the event was changed elsewhere meanwhile.</param>
    Task<EventResult> SaveAsync(EventEdit edit, string exceptions = "fail", bool overwrites = false);

    /// <param name="scope"><c>all</c>, <c>this</c> or <c>following</c>.</param>
    Task<EventResult> MoveAsync(EventMove move, string scope, string exceptions = "fail", bool overwrites = false);

    /// <summary>Puts a whole event or series into another calendar of the same account.</summary>
    Task<EventResult> MoveToAsync(EventSummary target, Guid calendarId);

    /// <summary>Changes one thing without the form, such as the title. Not for times, which <see cref="MoveAsync"/> knows how to handle.</summary>
    Task<EventResult> ChangeAsync(EventSummary target, EventPatch patch, string scope, bool overwrites = false);

    Task<EventResult> DeleteAsync(EventSummary target, string scope);

    /// <param name="isSeries">Answers for every occurrence.</param>
    /// <param name="delegateTo">Who goes instead, for the answer <c>delegated</c>.</param>
    Task<EventResult> RespondAsync(EventSummary target, string response, bool isSeries, MailAddress? delegateTo = null);
}
