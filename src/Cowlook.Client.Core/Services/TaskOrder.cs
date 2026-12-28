using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// The order of tasks. The server sorts in the same way (<c>TaskService.Order</c>); here it is needed for changes the server has
/// not answered yet.
/// </summary>
public static class TaskOrder
{
    /// <summary>Room between two neighbours, so that others fit between them later.</summary>
    private const double Distance = 1024;

    /// <summary>Two numbers closer than this leave no room for a third.</summary>
    private const double Closest = 1e-6;

    /// <summary>Orders open tasks. Whatever is equal keeps the order by hand, and tasks nobody has moved come first, the newest on top.</summary>
    /// <remarks>
    /// Calendars store the time of creation in whole seconds. The ids of cowlook contain a finer one, so two tasks that were typed
    /// quickly do not change places when the answer arrives.
    /// </remarks>
    public static IEnumerable<TaskSummary> Sort(IEnumerable<TaskSummary> tasks, TaskSort sort, TimeZoneInfo zone)
    {
        return (sort.By switch
        {
            "due" => By(task => (TaskDates.DayOf(task.Due, zone) ?? DateOnly.MaxValue).ToDateTime(TimeOnly.FromDateTime(TaskDates.LocalOf(task.Due, zone) ?? default))),
            "importance" => By(task => task.Importance switch { "high" => 0, "low" => 2, _ => 1 }),
            "title" => By(task => task.Title, StringComparer.CurrentCultureIgnoreCase),
            "created" => By(task => task.CreatedAt ?? DateTimeOffset.MaxValue),
            _ => By(task => task.SortOrder ?? double.NegativeInfinity)
        }).ThenBy(task => task.SortOrder ?? double.NegativeInfinity).ThenByDescending(task => task.CreatedAt ?? DateTimeOffset.MaxValue).ThenByDescending(task => task.TaskId);

        IOrderedEnumerable<TaskSummary> By<TKey>(Func<TaskSummary, TKey> key, IComparer<TKey>? comparer = null) =>
            sort.IsDescending ? tasks.OrderByDescending(key, comparer) : tasks.OrderBy(key, comparer);
    }

    /// <summary>
    /// The numbers that bring a task to another place. A task without a number stands before all that have one, so whatever comes
    /// after the moved one needs a number as well.
    /// </summary>
    /// <param name="tasks">In the order on the screen, which is the one by hand.</param>
    /// <param name="index">Where the task shall be when it is taken out of the list and put in again.</param>
    public static IReadOnlyList<(TaskSummary Task, double SortOrder)> Place(IReadOnlyList<TaskSummary> tasks, TaskSummary moved, int index)
    {
        var others = tasks.Where(task => task.TaskId != moved.TaskId).ToList();
        index = Math.Clamp(index, 0, others.Count);
        if (tasks.Count == 0 || (index < tasks.Count && tasks[index].TaskId == moved.TaskId))
        {
            return [];
        }

        var before = index == 0 ? null : others[index - 1].SortOrder;
        var firstNumbered = others.FindIndex(index, task => task.SortOrder is not null);
        var after = firstNumbered < 0 ? null : others[firstNumbered].SortOrder;
        TaskSummary[] unnumbered = [moved, .. others[index..(firstNumbered < 0 ? others.Count : firstNumbered)]];
        if (before is { } low && after is { } high && (high - low) / (unnumbered.Length + 1) < Closest)
        {
            // No room is left between the two. Everything from here on moves up.
            return [.. others[index..].Prepend(moved).Select((task, offset) => (task, low + (offset + 1) * Distance))];
        }

        var step = before is { } from && after is { } to ? (to - from) / (unnumbered.Length + 1) : Distance;
        var start = before ?? (after is { } first ? first - (unnumbered.Length + 1) * Distance : 0);
        return [.. unnumbered.Select((task, offset) => (task, start + (offset + 1) * step))];
    }
}
