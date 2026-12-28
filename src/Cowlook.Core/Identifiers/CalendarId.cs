namespace Cowlook.Core.Identifiers;

public readonly record struct CalendarId(Guid Value)
{
    public static CalendarId New() => new(Guid.CreateVersion7());
}
