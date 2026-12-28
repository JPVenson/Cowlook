namespace Cowlook.Core.Identifiers;

public readonly record struct CalendarItemId(Guid Value)
{
    public static CalendarItemId New() => new(Guid.CreateVersion7());
}
