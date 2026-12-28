namespace Cowlook.Core.Calendar;

/// <param name="Person">Address of the person or name of the group. Null for everybody without an entry of their own.</param>
public sealed record CalendarGrant(string? Person, bool IsGroup, string? Name, CalendarRights Rights);
