using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;

namespace Cowlook.Core.Repositories;

/// <param name="Listed">What the server says.</param>
/// <param name="Checkpoint">Null until the calendar was read completely.</param>
/// <param name="ComparedAt">When every version was compared last, whatever the server's marker said.</param>
public sealed record CalendarDto(
    CalendarId Id,
    AccountId AccountId,
    ListedCalendarDto Listed,
    CalendarPreferenceDto Preference,
    SyncCheckpoint? Checkpoint,
    DateTimeOffset? ComparedAt)
{
    public string Name => Preference.NameOverride ?? Listed.Name;
}
