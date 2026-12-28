namespace Cowlook.Contracts;

/// <summary>The invitation, answer or cancellation in a message, compared with the calendar (architecture/09, section 10).</summary>
/// <param name="Method"><c>request</c>, <c>cancel</c>, <c>reply</c>, <c>counter</c>, <c>other</c>, or <c>unreadable</c>.</param>
/// <param name="State">
/// <c>new</c>: not in the calendar. <c>current</c>: the calendar has this version. <c>updated</c>: the message is newer than the calendar.
/// <c>outdated</c>: the calendar is newer. <c>foreignSender</c>: the sender does not take part, so nothing can be applied.
/// </param>
/// <param name="IsInvited">False if the person is not in the list. Then the event can only be added.</param>
/// <param name="MyResponse">The answer in the calendar, otherwise <c>needsAction</c>. Null if the person is not invited.</param>
/// <param name="EventId">The event in the calendar, or null.</param>
/// <param name="Changes">For <c>updated</c>: what differs, out of <c>time</c>, <c>location</c>, <c>title</c> and <c>recurrence</c>.</param>
/// <param name="Attendee">For <c>reply</c>: who answered, and what. For <c>counter</c>: who suggests the time.</param>
/// <param name="Conflicts">What else is in the visible calendars at that time, at most five.</param>
/// <param name="Actions">
/// The buttons that make sense: <c>respond</c>, <c>add</c>, <c>update</c>, <c>remove</c> (delete the event), <c>take</c> (give the meeting the suggested time) and <c>show</c> (open it in
/// the calendar).
/// </param>
/// <param name="ApplyOnOpen">Call <c>invitation/apply</c> at once, without asking. It only records an answer or a cancellation.</param>
/// <param name="InformsOrganizer">Whether the calendar server tells the organiser about the answer.</param>
/// <param name="CurrentStart">For a suggested time: when the meeting is now, in the display zone.</param>
public sealed record InvitationCard(
    string Method,
    string State,
    string? Title = null,
    string? Location = null,
    string? Description = null,
    EventTime? Start = null,
    EventTime? End = null,
    string? DisplayStart = null,
    string? DisplayEnd = null,
    bool IsAllDay = false,
    Recurrence? Recurrence = null,
    Person? Organizer = null,
    IReadOnlyList<AttendeeSummary>? Attendees = null,
    bool IsInvited = false,
    string? MyResponse = null,
    Guid? EventId = null,
    string? OccurrenceKey = null,
    Guid? CalendarId = null,
    IReadOnlyList<string>? Changes = null,
    AttendeeSummary? Attendee = null,
    IReadOnlyList<EventSummary>? Conflicts = null,
    IReadOnlyList<string>? Actions = null,
    bool ApplyOnOpen = false,
    bool InformsOrganizer = false,
    string? CurrentStart = null,
    string? CurrentEnd = null);
