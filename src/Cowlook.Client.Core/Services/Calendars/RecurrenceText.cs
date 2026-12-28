using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Says in a sentence how often something repeats, for example "Every 2 weeks on Monday and Wednesday until 30 June 2027".</summary>
/// <param name="text">Looks up the building blocks, whose names begin with <c>Repeat.</c></param>
public sealed class RecurrenceText(Func<string, string> text, CultureInfo culture)
{
    /// <param name="start">First day of the series. It stands in for what a pattern leaves out.</param>
    public string Describe(Recurrence? recurrence, DateOnly start)
    {
        if (recurrence is null)
        {
            return text("Repeat.never");
        }

        var sentence = recurrence.Pattern is { } pattern ? Describe(pattern, start) : text("Repeat.custom");
        if (recurrence.Until is { } until)
        {
            sentence += Format("Repeat.until", until.ToString(text("Repeat.untilFormat"), culture));
        }
        else if (recurrence.Count is { } count)
        {
            sentence += Format(count == 1 ? "Repeat.count.1" : "Repeat.count", count);
        }

        return sentence;
    }

    public string Position(string position) => text($"Repeat.position.{position}");

    public string DayName(string day) => culture.DateTimeFormat.GetDayName(CalendarPreferences.ParseDay(day));

    private string Describe(RecurrencePattern pattern, DateOnly start)
    {
        var key = $"Repeat.{pattern.Type}{(pattern.Interval == 1 ? ".1" : "")}";
        var month = culture.DateTimeFormat.GetMonthName(pattern.Month ?? start.Month);
        var position = Position(pattern.Position ?? "first");
        var days = pattern.DaysOfWeek is { Count: > 0 } named ? named : [CalendarPreferences.NameOf(start.DayOfWeek)];
        return pattern.Type switch
        {
            "daily" => Format(key, pattern.Interval),
            "weekly" => Format(key, pattern.Interval, DayNames(days, pattern.FirstDayOfWeek)),
            "monthlyOnDay" => Format(key, pattern.Interval, pattern.DayOfMonth ?? start.Day),
            "monthlyOnWeekday" => Format(key, pattern.Interval, position, DayName(days[0])),
            "yearlyOnDate" => Format(key, pattern.Interval,
                new DateOnly(2024, pattern.Month ?? start.Month, 1).AddDays((pattern.DayOfMonth ?? start.Day) - 1).ToString(text("Repeat.dateFormat"), culture)),
            "yearlyOnWeekday" => Format(key, pattern.Interval, position, DayName(days[0]), month),
            _ => text("Repeat.custom")
        };
    }

    private string DayNames(IReadOnlyList<string> days, string? firstDay)
    {
        var first = firstDay is null ? culture.DateTimeFormat.FirstDayOfWeek : CalendarPreferences.ParseDay(firstDay);
        DayOfWeek[] chosen = [.. CalendarDays.Week(first).Where(day => days.Contains(CalendarPreferences.NameOf(day)))];
        if (chosen.Length == 5 && !chosen.Contains(DayOfWeek.Saturday) && !chosen.Contains(DayOfWeek.Sunday))
        {
            return text("Repeat.workdays");
        }

        string[] names = [.. chosen.Select(culture.DateTimeFormat.GetDayName)];
        return names.Length < 2 ? names.FirstOrDefault() ?? "" : $"{string.Join(", ", names[..^1])} {text("Repeat.and")} {names[^1]}";
    }

    private string Format(string key, params object[] values) => string.Format(culture, text(key), values);
}
