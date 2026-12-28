using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Chooses what My Day offers: what is late, what is due today, and what was written down lately.</summary>
public static class TaskSuggestions
{
    /// <summary>More than this nobody reads in the morning.</summary>
    public const int MostOfAKind = 10;

    private const int RecentDays = 7;

    public static IReadOnlyList<TaskSuggestion> Choose(IEnumerable<TaskSummary> tasks, DateOnly today, TimeZoneInfo zone)
    {
        var open = tasks.DistinctBy(task => task.TaskId).Where(task => !TaskEdit.IsDone(task) && task.MyDay != today).ToList();
        var due = open.Where(task => TaskDates.DayOf(task.Due, zone) <= today).OrderBy(task => TaskDates.DayOf(task.Due, zone)).ToList();
        var recent = open.Except(due).Where(task => task.CreatedAt is { } created && DayOf(created) > today.AddDays(-RecentDays)).OrderByDescending(task => task.CreatedAt);
        return
        [
            .. due.Where(task => TaskDates.DayOf(task.Due, zone) < today).TakeLast(MostOfAKind).Reverse().Select(task => new TaskSuggestion(task, "overdue")),
            .. due.Where(task => TaskDates.DayOf(task.Due, zone) == today).Take(MostOfAKind).Select(task => new TaskSuggestion(task, "today")),
            .. recent.Take(MostOfAKind).Select(task => new TaskSuggestion(task, "recent"))
        ];

        DateOnly DayOf(DateTimeOffset time) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, zone).DateTime);
    }
}
