using NodaTime;

namespace Cowlook.Providers.Dav.Recurrence;

/// <summary>One entry of BYDAY.</summary>
/// <param name="Position">The nth such day of the month or year, from the end if negative. Zero for every one.</param>
internal readonly record struct WeekdayRule(IsoDayOfWeek Day, int Position);
