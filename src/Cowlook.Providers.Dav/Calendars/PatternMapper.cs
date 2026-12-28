using System.Globalization;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Maps the six patterns of the editor to rules and back (architecture/09, 8.6).</summary>
internal static class PatternMapper
{
    /// <returns>Nothing if the rule is not exactly one of the patterns. It is then shown as text and kept.</returns>
    public static (RecurrencePattern? Pattern, RecurrenceRange? Range) FromRule(RecurrenceRule rule, EventTime start)
    {
        var usesTimes = rule.Hours.Count != 0 || rule.Minutes.Count != 0 || rule.Seconds.Count != 0;
        if (usesTimes || rule.YearDays.Count != 0 || rule.WeekNumbers.Count != 0 || rule.Interval > RecurrencePattern.MaxInterval
            || rule.Count > RecurrenceRange.MaxCount || rule is { Count: not null, Until: not null }
            || FindPattern(rule, start.Date) is not { } pattern)
        {
            return (null, null);
        }

        return (pattern, new(rule.Until is null ? null : LastDay(rule.Until, start), rule.Count));
    }

    /// <summary>Writes a rule. Its end is the end of the last day in the zone of the series.</summary>
    /// <exception cref="CalendarEditException">The draft is not complete or contradicts itself.</exception>
    public static string ToRule(RecurrenceDraft draft, EventTime start)
    {
        var (pattern, range) = draft;
        if (pattern.Interval is < 1 or > RecurrencePattern.MaxInterval || range.Count is < 1 or > RecurrenceRange.MaxCount
            || range is { Count: not null, Until: not null })
        {
            throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
        }

        var parts = new List<string> { "FREQ=" + FrequencyName(pattern.Type) };
        if (pattern.Interval > 1)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"INTERVAL={pattern.Interval}"));
        }

        parts.AddRange(FormatDays(pattern));
        if (range.Count is { } count)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"COUNT={count}"));
        }
        else if (range.Until is { } until)
        {
            parts.Add("UNTIL=" + FormatUntil(start.WithLocal(until.At(new(23, 59, 59)))));
        }

        return string.Join(';', parts);
    }

    /// <summary>UNTIL is in UTC if the start has a zone, and has the form of the start otherwise (RFC 5545, 3.3.10).</summary>
    public static string FormatUntil(EventTime last) =>
        last.Kind == TimeKind.Zoned ? CalendarValues.FormatInstant(last.Instant!.Value) : CalendarValues.FormatTime(last);

    private static RecurrencePattern? FindPattern(RecurrenceRule rule, LocalDate start)
    {
        var hasDays = rule.Weekdays.Count != 0;
        var monthDay = rule.MonthDays.Count switch { 0 => start.Day, 1 when rule.MonthDays[0] > 0 => rule.MonthDays[0], _ => 0 };
        var month = rule.Months.Count switch { 0 => start.Month, 1 => rule.Months[0], _ => 0 };
        switch (rule.Frequency)
        {
            case RecurrenceFrequency.Daily when !hasDays && rule is { MonthDays.Count: 0, Months.Count: 0, SetPositions.Count: 0 }:
                return new(RecurrencePatternType.Daily, rule.Interval);

            case RecurrenceFrequency.Weekly when rule is { MonthDays.Count: 0, Months.Count: 0, SetPositions.Count: 0 }
                && rule.Weekdays.All(day => day.Position == 0):
                return new(RecurrencePatternType.Weekly, rule.Interval)
                {
                    DaysOfWeek = hasDays ? [.. rule.Weekdays.Select(day => day.Day).Order()] : [start.DayOfWeek],
                    FirstDayOfWeek = rule.WeekStart
                };

            case RecurrenceFrequency.Monthly when !hasDays && monthDay != 0 && rule is { Months.Count: 0, SetPositions.Count: 0 }:
                return new(RecurrencePatternType.MonthlyOnDay, rule.Interval) { DayOfMonth = monthDay };

            case RecurrenceFrequency.Monthly when FindPosition(rule) is { } position && rule is { MonthDays.Count: 0, Months.Count: 0 }:
                return new(RecurrencePatternType.MonthlyOnWeekday, rule.Interval)
                {
                    DaysOfWeek = [rule.Weekdays[0].Day],
                    Position = position
                };

            case RecurrenceFrequency.Yearly when !hasDays && monthDay != 0 && month != 0 && rule.SetPositions.Count == 0:
                return new(RecurrencePatternType.YearlyOnDate, rule.Interval) { Month = month, DayOfMonth = monthDay };

            case RecurrenceFrequency.Yearly when FindPosition(rule) is { } position && rule is { MonthDays.Count: 0, Months.Count: 1 }:
                return new(RecurrencePatternType.YearlyOnWeekday, rule.Interval)
                {
                    Month = month,
                    DaysOfWeek = [rule.Weekdays[0].Day],
                    Position = position
                };

            default:
                return null;
        }
    }

    /// <summary>"The second Tuesday" is written as BYDAY=2TU or as BYDAY=TU;BYSETPOS=2.</summary>
    private static WeekPosition? FindPosition(RecurrenceRule rule)
    {
        if (rule.Weekdays is not [var weekday])
        {
            return null;
        }

        var position = (weekday.Position, rule.SetPositions) switch
        {
            (not 0, []) => weekday.Position,
            (0, [var only]) => only,
            _ => 0
        };
        return position is -1 or (>= 1 and <= 4) ? (WeekPosition)position : null;
    }

    public static LocalDate LastDay(EventTime until, EventTime start)
    {
        if (until.Kind == TimeKind.Date || start.Kind == TimeKind.Date)
        {
            return until.Date;
        }

        var local = until.Kind == TimeKind.Utc ? start.WithInstant(until.Instant!.Value).Local : until.Local;

        // An end before the time of day excludes the occurrence of that day.
        return local.TimeOfDay < start.Nominal.TimeOfDay ? local.Date.PlusDays(-1) : local.Date;
    }

    private static string FrequencyName(RecurrencePatternType type) => type switch
    {
        RecurrencePatternType.Daily => "DAILY",
        RecurrencePatternType.Weekly => "WEEKLY",
        RecurrencePatternType.MonthlyOnDay or RecurrencePatternType.MonthlyOnWeekday => "MONTHLY",
        _ => "YEARLY"
    };

    private static IEnumerable<string> FormatDays(RecurrencePattern pattern)
    {
        var isYearly = pattern.Type is RecurrencePatternType.YearlyOnDate or RecurrencePatternType.YearlyOnWeekday;
        var isOnDay = pattern.Type is RecurrencePatternType.MonthlyOnDay or RecurrencePatternType.YearlyOnDate;
        var isOnWeekday = pattern.Type is RecurrencePatternType.MonthlyOnWeekday or RecurrencePatternType.YearlyOnWeekday;
        var isComplete = (!isYearly || pattern.Month is >= 1 and <= 12)
            && (!isOnDay || pattern.DayOfMonth is >= 1 and <= 31)
            && (!isOnWeekday || (pattern.DaysOfWeek.Count == 1 && pattern.Position is not null))
            && (pattern.Type != RecurrencePatternType.Weekly || pattern.DaysOfWeek.Count != 0)
            && !pattern.DaysOfWeek.Contains(IsoDayOfWeek.None) && pattern.FirstDayOfWeek != IsoDayOfWeek.None;
        if (!isComplete)
        {
            throw new CalendarEditException(CalendarEditProblem.RecurrenceUnsupported);
        }

        if (isYearly)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"BYMONTH={pattern.Month}");
        }

        if (isOnDay)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"BYMONTHDAY={pattern.DayOfMonth}");
        }

        if (isOnWeekday || pattern.Type == RecurrencePatternType.Weekly)
        {
            yield return "BYDAY=" + string.Join(',', pattern.DaysOfWeek.Distinct().Order().Select(RecurrenceRule.FormatDay));
        }

        if (isOnWeekday)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"BYSETPOS={(int)pattern.Position!}");
        }

        if (pattern.Type == RecurrencePatternType.Weekly)
        {
            yield return "WKST=" + RecurrenceRule.FormatDay(pattern.FirstDayOfWeek);
        }
    }
}
