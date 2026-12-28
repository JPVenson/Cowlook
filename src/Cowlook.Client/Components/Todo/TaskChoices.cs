using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;

namespace Cowlook.Client.Components.Todo;

/// <summary>The menus for due date, reminder and repetition. The line for a new task and the details offer the same.</summary>
internal static class TaskChoices
{
    private const int MorningHour = 9;

    /// <param name="choose">Gets null when the date is taken away.</param>
    /// <param name="pick">Opens a calendar.</param>
    public static IReadOnlyList<MenuItem> Due(DateOnly today, DateOnly? due, MailText text, Func<DateOnly?, Task> choose, Func<Task> pick)
    {
        var week = TaskDates.NextWeek(today);
        List<MenuItem> items =
        [
            new("tasks.due.today", $"{text["Todo.Today"]} ({today.ToString("ddd", text.Culture)})", () => choose(today), "calendar"),
            new("tasks.due.tomorrow", $"{text["Todo.Tomorrow"]} ({today.AddDays(1).ToString("ddd", text.Culture)})", () => choose(today.AddDays(1)), "calendar"),
            new("tasks.due.week", $"{text["Todo.NextWeek"]} ({week.ToString("ddd", text.Culture)})", () => choose(week), "calendar"),
            new("tasks.due.pick", text["Todo.PickDay"], pick, StartsGroup: true)
        ];
        return due is null ? items : [.. items, new("tasks.due.remove", text["Todo.RemoveDue"], () => choose(null), "trash", StartsGroup: true)];
    }

    /// <param name="now">Wall-clock time here.</param>
    public static IReadOnlyList<MenuItem> Reminder(DateTime now, bool hasReminder, MailText text, Func<DateTime?, Task> choose, Func<Task> pick)
    {
        // Three hours from now on the full hour, as long as that is still today.
        var later = now.Date.AddHours(now.Hour + 4);
        var today = DateOnly.FromDateTime(now);
        var (tomorrow, week) = (Morning(today.AddDays(1)), Morning(TaskDates.NextWeek(today)));
        List<MenuItem> items =
        [
            new("tasks.remind.tomorrow", $"{text["Todo.Tomorrow"]} ({Short(tomorrow)})", () => choose(tomorrow), "bell"),
            new("tasks.remind.week", $"{text["Todo.NextWeek"]} ({Short(week)})", () => choose(week), "bell"),
            new("tasks.remind.pick", text["Todo.PickTime"], pick, StartsGroup: true)
        ];
        if (later.Date == now.Date)
        {
            items.Insert(0, new("tasks.remind.later", $"{text["Todo.RemindLater"]} ({later.ToString("t", text.Culture)})", () => choose(later), "bell"));
        }

        return hasReminder ? [.. items, new("tasks.remind.remove", text["Todo.RemoveReminder"], () => choose(null), "trash", StartsGroup: true)] : items;

        // In a longer format "t" would be the first letter of AM and PM.
        string Short(DateTime time) => $"{time.ToString("ddd", text.Culture)}, {time.ToString("t", text.Culture)}";

        static DateTime Morning(DateOnly day) => day.ToDateTime(new(MorningHour, 0));
    }

    /// <param name="day">The day it is due, or today. It decides about the day of the week, month or year.</param>
    public static IReadOnlyList<MenuItem> Repeat(DateOnly day, Recurrence? recurrence, MailText text, Func<Recurrence?, Task> choose, Func<Task> customise)
    {
        var chosen = TaskRepetition.PresetOf(recurrence, day);
        List<MenuItem> items =
        [
            .. TaskRepetition.Presets.Select(preset => new MenuItem($"tasks.repeat.{preset}", text[$"Todo.Repeat.{preset}"], () => choose(TaskRepetition.Create(preset, day)), IsChecked: preset == chosen)),
            new("tasks.repeat.custom", text["Todo.Repeat.custom"], customise, IsChecked: recurrence is not null && chosen is null, StartsGroup: true)
        ];
        return recurrence is null ? items : [.. items, new("tasks.repeat.remove", text["Todo.RemoveRepeat"], () => choose(null), "trash", StartsGroup: true)];
    }
}
