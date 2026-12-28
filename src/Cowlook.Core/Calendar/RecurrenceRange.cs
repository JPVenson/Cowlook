using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>The end of a series: never if both are null, otherwise one of them.</summary>
/// <param name="Until">The last day, in the zone of the series. Inclusive.</param>
public sealed record RecurrenceRange(LocalDate? Until, int? Count)
{
    public const int MaxCount = 999;

    public static readonly RecurrenceRange Never = new(null, null);
}
