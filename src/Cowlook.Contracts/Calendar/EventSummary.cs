namespace Cowlook.Contracts;

/// <summary>One appearance of an event in the calendar, with everything a card shows.</summary>
/// <param name="EventId">The single event or the series.</param>
/// <param name="OccurrenceKey">Which occurrence of the series. Null for a single event and for the series itself.</param>
/// <param name="Kind"><c>single</c>, <c>occurrence</c>, <c>exception</c> (an occurrence that differs), or <c>series</c> in a detail.</param>
/// <param name="End">Exclusive.</param>
/// <param name="DisplayStart">Wall-clock time in the display zone, <c>yyyy-MM-ddTHH:mm:ss</c>. Midnight for a whole day.</param>
/// <param name="DisplayEnd">The same for the end. For one whole day this is midnight of the next one.</param>
/// <param name="ShowAs"><c>free</c>, <c>tentative</c>, <c>busy</c>, <c>outOfOffice</c>, <c>workingElsewhere</c> or <c>unknown</c>.</param>
/// <param name="Classification"><c>normal</c>, <c>private</c> or <c>confidential</c>.</param>
/// <param name="Status"><c>confirmed</c>, <c>tentative</c> or <c>cancelled</c>.</param>
/// <param name="IsOrganizer">The person organises this meeting.</param>
/// <param name="MyResponse">
/// <c>needsAction</c>, <c>accepted</c>, <c>tentative</c>, <c>declined</c> or <c>delegated</c>. Null if the person is not invited.
/// </param>
/// <param name="CanEdit">False for read-only calendars, for damaged entries and for meetings of somebody else.</param>
/// <param name="CanRespond">The person is invited and can answer.</param>
/// <param name="Etag">Version of the whole series. Send it as <c>If-Match</c> with a change.</param>
public sealed record EventSummary(
    Guid EventId,
    string? OccurrenceKey,
    Guid CalendarId,
    Guid AccountId,
    string Kind,
    string Title,
    string? Location,
    EventTime Start,
    EventTime End,
    string DisplayStart,
    string DisplayEnd,
    bool IsAllDay,
    string ShowAs,
    string Classification,
    string Status,
    bool IsRecurring,
    bool IsOrganizer,
    Person? Organizer,
    string? MyResponse,
    bool HasAttendees,
    bool HasReminder,
    bool HasAttachments,
    IReadOnlyList<string> Categories,
    string? JoinUrl,
    bool CanEdit,
    bool CanRespond,
    string Etag);
