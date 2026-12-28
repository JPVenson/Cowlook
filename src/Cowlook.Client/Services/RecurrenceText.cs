using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Says in words how a task repeats.</summary>
internal static class TaskRecurrenceText
{
    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday"];
    private static readonly string[] Week = [.. Weekdays, "saturday", "sunday"];

    public static string Describe(Recurrence recurrence, MailText text)
    {
        if (recurrence.Pattern is not { } pattern)
        {
            return text["Todo.Rule.other"];
        }

        var days = pattern.DaysOfWeek ?? [];
        var sentence = pattern.Type switch
        {
            "weekly" when pattern.Interval == 1 && days.Count == 5 && Weekdays.All(days.Contains) => text["Todo.Every.workday"],
            "weekly" when days.Count > 0 => Format("Todo.Rule.onDays", Every("week"), Days(days, text)),
            "weekly" => Every("week"),
            "monthlyOnDay" => Format("Todo.Rule.onDay", Every("month"), pattern.DayOfMonth),
            "monthlyOnWeekday" => Format("Todo.Rule.onWeekday", Every("month"), Position(pattern, text), Days(days, text)),
            "yearlyOnDate" => Format("Todo.Rule.onDate", Every("year"), DateOf(pattern, text)),
            "yearlyOnWeekday" => Format("Todo.Rule.onWeekdayOf", Every("year"), Position(pattern, text), Days(days, text), MonthOf(pattern, text)),
            _ => Every("day")
        };
        return recurrence switch
        {
            { Until: { } until } => Format("Todo.Rule.until", sentence, until.ToString(text.IsGerman ? "d. MMMM yyyy" : "d MMMM yyyy", text.Culture)),
            { Count: 1 } => Format("Todo.Rule.once", sentence),
            { Count: { } count } => Format("Todo.Rule.count", sentence, count),
            _ => sentence
        };

        string Every(string unit) => pattern.Interval == 1 ? text[$"Todo.Every.{unit}"] : Format($"Todo.Every.{unit}s", pattern.Interval);
        string Format(string key, params object?[] values) => string.Format(text.Culture, text[key], values);
    }

    /// <summary>The name of a day such as <c>monday</c>.</summary>
    public static string DayName(string day, MailText text) => text.Culture.DateTimeFormat.GetDayName(Enum.Parse<DayOfWeek>(day, ignoreCase: true));

    public static string Position(RecurrencePattern pattern, MailText text) => text[$"Todo.Position.{pattern.Position}"];

    public static string MonthOf(RecurrencePattern pattern, MailText text) => text.Culture.DateTimeFormat.GetMonthName(pattern.Month ?? 1);

    /// <summary>Day and month, for example 28 December. A leap year, so that every day exists.</summary>
    public static string DateOf(RecurrencePattern pattern, MailText text) => new DateOnly(2024, pattern.Month ?? 1, pattern.DayOfMonth ?? 1).ToString(text.IsGerman ? "d. MMMM" : "d MMMM", text.Culture);

    private static string Days(IReadOnlyList<string> days, MailText text)
    {
        string[] names = [.. Week.Where(days.Contains).Select(day => DayName(day, text))];
        return names.Length < 2 ? string.Concat(names) : $"{string.Join(", ", names[..^1])} {text["Todo.And"]} {names[^1]}";
    }
}
