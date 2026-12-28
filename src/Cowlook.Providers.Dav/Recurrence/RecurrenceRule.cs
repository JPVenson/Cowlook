using System.Globalization;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Calendars;
using NodaTime;

namespace Cowlook.Providers.Dav.Recurrence;

/// <summary>A value of RRULE (RFC 5545, 3.3.10).</summary>
internal sealed record RecurrenceRule
{
    private static readonly string[] DayNames = ["MO", "TU", "WE", "TH", "FR", "SA", "SU"];

    public RecurrenceFrequency Frequency { get; private init; }

    public int Interval { get; private init; } = 1;

    public int? Count { get; private init; }

    /// <summary>A date, a UTC time or a floating time, as it was written.</summary>
    public EventTime? Until { get; private init; }

    public IReadOnlyList<int> Seconds { get; private init; } = [];

    public IReadOnlyList<int> Minutes { get; private init; } = [];

    public IReadOnlyList<int> Hours { get; private init; } = [];

    public IReadOnlyList<WeekdayRule> Weekdays { get; private init; } = [];

    public IReadOnlyList<int> MonthDays { get; private init; } = [];

    public IReadOnlyList<int> YearDays { get; private init; } = [];

    public IReadOnlyList<int> WeekNumbers { get; private init; } = [];

    public IReadOnlyList<int> Months { get; private init; } = [];

    public IReadOnlyList<int> SetPositions { get; private init; } = [];

    public IsoDayOfWeek WeekStart { get; private init; } = IsoDayOfWeek.Monday;

    /// <returns>Null if the rule is damaged or has a part this evaluator does not know, such as RSCALE.</returns>
    public static RecurrenceRule? Parse(string text)
    {
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0 || !parts.TryAdd(part[..equals].ToUpperInvariant(), part[(equals + 1)..].ToUpperInvariant()))
            {
                return null;
            }
        }

        if (!parts.Remove("FREQ", out var name) || !Enum.TryParse<RecurrenceFrequency>(name, ignoreCase: true, out var frequency)
            || !Enum.IsDefined(frequency) || char.IsAsciiDigit(name[0]))
        {
            return null;
        }

        RecurrenceRule? rule = new() { Frequency = frequency };
        foreach (var (key, value) in parts)
        {
            rule = rule.With(key, value);
            if (rule is null)
            {
                return null;
            }
        }

        return rule;
    }

    public static string FormatDay(IsoDayOfWeek day) => DayNames[(int)day - 1];

    /// <summary>
    /// Replaces or removes one part and leaves the others as they are.
    /// </summary>
    public static string SetPart(string rule, string name, string? value)
    {
        var parts = rule.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        var index = parts.FindIndex(part => part.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));
        if (value is null)
        {
            if (index >= 0)
            {
                parts.RemoveAt(index);
            }
        }
        else if (index >= 0)
        {
            parts[index] = $"{name}={value}";
        }
        else
        {
            parts.Add($"{name}={value}");
        }

        return string.Join(';', parts);
    }

    private RecurrenceRule? With(string key, string value)
    {
        switch (key)
        {
            case "INTERVAL":
                return ReadNumber(value) is >= 1 and { } interval ? this with { Interval = interval } : null;
            case "COUNT":
                return ReadNumber(value) is >= 1 and { } count ? this with { Count = count } : null;
            case "UNTIL":
                return CalendarValues.ReadTime(value, zone: null) is { } until ? this with { Until = until } : null;
            case "WKST":
                return ReadDay(value) is { } day ? this with { WeekStart = day } : null;
            case "BYSECOND":
                // 60 is a leap second, which no clock here knows.
                return ReadNumbers(value, 0, 60) is { } seconds ? this with { Seconds = [.. seconds.Select(item => Math.Min(item, 59)).Distinct()] } : null;
            case "BYMINUTE":
                return ReadNumbers(value, 0, 59) is { } minutes ? this with { Minutes = minutes } : null;
            case "BYHOUR":
                return ReadNumbers(value, 0, 23) is { } hours ? this with { Hours = hours } : null;
            case "BYDAY":
                return ReadWeekdays(value) is { } weekdays ? this with { Weekdays = weekdays } : null;
            case "BYMONTHDAY":
                return ReadNumbers(value, 1, 31, isSigned: true) is { } monthDays ? this with { MonthDays = monthDays } : null;
            case "BYYEARDAY":
                return ReadNumbers(value, 1, 366, isSigned: true) is { } yearDays ? this with { YearDays = yearDays } : null;
            case "BYWEEKNO":
                return ReadNumbers(value, 1, 53, isSigned: true) is { } weeks ? this with { WeekNumbers = weeks } : null;
            case "BYMONTH":
                return ReadNumbers(value, 1, 12) is { } months ? this with { Months = months } : null;
            case "BYSETPOS":
                return ReadNumbers(value, 1, 366, isSigned: true) is { } positions ? this with { SetPositions = positions } : null;
            default:
                return null;
        }
    }

    private static int? ReadNumber(string text) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static List<int>? ReadNumbers(string text, int minimum, int maximum, bool isSigned = false)
    {
        var numbers = new SortedSet<int>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
        {
            if (ReadNumber(part) is not { } number || Math.Abs((long)number) < minimum || Math.Abs((long)number) > maximum
                || (number < 0 && !isSigned))
            {
                return null;
            }

            numbers.Add(number);
        }

        return [.. numbers];
    }

    private static List<WeekdayRule>? ReadWeekdays(string text)
    {
        var days = new List<WeekdayRule>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var position = part.Length == 2 ? 0 : part.Length > 2 ? ReadNumber(part[..^2]) : null;
            if (position is not (>= -53 and <= 53) || (part.Length > 2 && position == 0) || ReadDay(part[^2..]) is not { } day)
            {
                return null;
            }

            days.Add(new(day, position.Value));
        }

        return [.. days.Distinct()];
    }

    private static IsoDayOfWeek? ReadDay(string text) =>
        Array.IndexOf(DayNames, text) is >= 0 and var index ? (IsoDayOfWeek)(index + 1) : null;
}
