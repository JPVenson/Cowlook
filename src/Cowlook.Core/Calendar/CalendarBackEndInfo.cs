namespace Cowlook.Core.Calendar;

/// <param name="OrganizerAddresses">Addresses that can organise a meeting. On SOGo exactly one.</param>
/// <param name="UserAddresses">Every address the server recognises as this user in a list of attendees.</param>
/// <param name="CanCreateCalendars">The server creates calendars on request.</param>
public sealed record CalendarBackEndInfo(
    SchedulingModes Scheduling,
    InboundScheduling Inbound,
    IReadOnlyList<string> OrganizerAddresses,
    IReadOnlyList<string> UserAddresses,
    bool CanCreateCalendars);
