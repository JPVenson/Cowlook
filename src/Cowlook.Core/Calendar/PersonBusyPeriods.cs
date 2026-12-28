using NodaTime;

namespace Cowlook.Core.Calendar;

/// <param name="Busy">Null if the server does not know the person. Not in order, and they can overlap.</param>
/// <param name="BusyDays">Whole days, which begin and end where the person is who looks at them.</param>
public sealed record PersonBusyPeriods(string Address, IReadOnlyList<Interval>? Busy, IReadOnlyList<LocalDate> BusyDays);
