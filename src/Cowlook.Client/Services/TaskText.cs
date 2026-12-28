using Cowlook.Client.Core.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

/// <summary>Days and times of tasks in words.</summary>
internal static class TaskText
{
    /// <summary>Yesterday, today and tomorrow by name, other days with their date, and the year if it is another one.</summary>
    public static string Day(DateOnly day, DateOnly today, MailText text) => (day.DayNumber - today.DayNumber) switch
    {
        -1 => text["Todo.Yesterday"],
        0 => text["Todo.Today"],
        1 => text["Todo.Tomorrow"],
        _ => day.ToString((text.IsGerman, day.Year == today.Year) switch { (true, true) => "ddd, d. MMM", (true, false) => "ddd, d. MMM yyyy", (false, true) => "ddd, d MMM", _ => "ddd, d MMM yyyy" }, text.Culture)
    };

    public static string Moment(DateTime time, DateOnly today, MailText text) => $"{Day(DateOnly.FromDateTime(time), today, text)}, {time.ToString("t", text.Culture)}";

    /// <summary>The due day, with the time if another program gave it one.</summary>
    public static string Due(EventTime due, DateOnly today, TimeZoneInfo zone, MailText text) =>
        TaskDates.LocalOf(due, zone) is { } time ? Moment(time, today, text) : Day(TaskDates.DayOf(due, zone) ?? today, today, text);

    public static string PlaceName(ITaskService tasks, MailText text) => tasks.Search.Length > 0 ? text["Todo.Results"]
        : tasks.Place.ListId is null ? text[$"Todo.View.{tasks.Place.View}"] : tasks.List?.Name ?? "";
}
