namespace Cowlook.Core.Calendar;

/// <param name="Kind">Only for somebody new. An attendee who is there already keeps what another program has said.</param>
public sealed record AttendeeDraft(string Address, string? Name, AttendeeRole Role = AttendeeRole.Required, AttendeeKind Kind = AttendeeKind.Individual);
