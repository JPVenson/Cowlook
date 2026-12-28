namespace Cowlook.Core.Calendar;

public sealed record AttendeeDraft(string Address, string? Name, AttendeeRole Role = AttendeeRole.Required);
