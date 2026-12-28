using System.Globalization;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Core.Calendar;

/// <summary>
/// Identifies an occurrence by its original start (architecture/09, 6.4): the UTC instant for <c>Utc</c> and <c>Zoned</c>
/// series, the local value for <c>Floating</c> and the date for <c>Date</c>. It is a position in the series, not an id.
/// </summary>
public static class OccurrenceKey
{
    private static readonly LocalDateTimePattern LocalPattern =
        LocalDateTimePattern.CreateWithInvariantCulture("uuuuMMdd'T'HHmmss");

    private static readonly LocalDatePattern DatePattern = LocalDatePattern.CreateWithInvariantCulture("uuuuMMdd");

    public static string Format(EventTime originalStart) => originalStart.Kind switch
    {
        TimeKind.Date => DatePattern.Format(originalStart.Date),
        TimeKind.Floating => LocalPattern.Format(originalStart.Local),
        _ => LocalPattern.Format(originalStart.Instant!.Value.InUtc().LocalDateTime) + "Z"
    };

    /// <summary>
    /// Expresses an original start in the value type of the series. Other programs write a date for a series with times, or
    /// a time for a series of days.
    /// </summary>
    public static EventTime Align(EventTime originalStart, EventTime seriesStart) => (originalStart.Kind, seriesStart.Kind) switch
    {
        (TimeKind.Date, TimeKind.Date) => originalStart,
        (TimeKind.Date, _) => seriesStart.WithLocal(originalStart.Date + seriesStart.Local.TimeOfDay),
        (_, TimeKind.Date) => EventTime.AllDay(originalStart.Date),
        (TimeKind.Floating, _) => seriesStart.WithLocal(originalStart.Local),
        (_, TimeKind.Floating) => seriesStart.WithLocal(originalStart.Local),
        _ => seriesStart.WithInstant(originalStart.Instant!.Value)
    };

    /// <returns>The original start in the value type of the series, or null if the key does not have its form.</returns>
    public static EventTime? Parse(string key, EventTime seriesStart)
    {
        ArgumentNullException.ThrowIfNull(key);
        switch (seriesStart.Kind)
        {
            case TimeKind.Date:
                return DatePattern.Parse(key) is { Success: true } date ? EventTime.AllDay(date.Value) : null;
            case TimeKind.Floating:
                return LocalPattern.Parse(key) is { Success: true } local ? EventTime.Floating(local.Value) : null;
            default:
                return key.EndsWith('Z') && LocalPattern.Parse(key[..^1]) is { Success: true } utc
                    ? seriesStart.WithInstant(utc.Value.InUtc().ToInstant())
                    : null;
        }
    }
}
