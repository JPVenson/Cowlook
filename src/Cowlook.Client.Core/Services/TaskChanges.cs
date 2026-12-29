using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What has to be sent for a new date, reminder or repetition. The three depend on one another.</summary>
public static class TaskChanges
{
    public static TaskChangeRequest SetMyDay(bool isIn, DateOnly today) => isIn ? new(MyDay: today) : new(Clear: ["myDay"]);

    /// <param name="day">Null takes the date away, and with it the repetition, which has nothing to count from any more.</param>
    public static TaskChangeRequest SetDue(TaskDetail task, DateOnly? day, TimeZoneInfo zone)
    {
        var (due, start) = (task.Summary.Due, task.Summary.Start);
        if (day is not { } wanted)
        {
            return new(Reminders: TaskReminders.ToFixed(task.Reminders, due ?? start, zone), Clear: task.Summary.IsRecurring ? ["due", "recurrence"] : ["due"]);
        }

        if (task.Recurrence is not { Pattern: { } pattern } recurrence)
        {
            return new(Due: TaskDates.ToDue(wanted, due, start, zone));
        }

        var moved = TaskRepetition.MoveTo(pattern, wanted);
        wanted = TaskRepetition.FirstDay(moved, wanted);
        return new(Due: TaskDates.ToDue(wanted, due, start, zone), Clear: start is null ? null : ["start"],
            Recurrence: moved == pattern && !(recurrence.Until < wanted) ? null : new(moved, recurrence.Until < wanted ? null : recurrence.Until, recurrence.Count));
    }

    /// <param name="recurrence">Null ends the repetition. The date stays.</param>
    /// <param name="isRolling">The list has one task at a time for it (<see cref="TaskListSummary.IsRolling"/>).</param>
    public static TaskChangeRequest SetRecurrence(TaskDetail task, Recurrence? recurrence, DateOnly today, TimeZoneInfo zone, bool isRolling = false)
    {
        if (recurrence is not { Pattern: { } pattern })
        {
            return new(Clear: ["recurrence"]);
        }

        var (due, start) = (task.Summary.Due, task.Summary.Start);
        var day = TaskDates.DayOf(due ?? start, zone);
        var first = TaskRepetition.FirstDay(pattern, day ?? today);
        var newDue = due is not null && first == day ? due : TaskDates.ToDue(first, due, start, zone);

        // A start on another day would not fit the rule, and cowlook does not show it.
        var hasOtherStart = start is not null && TaskDates.DayOf(start, zone) != first;
        return new(Due: newDue == due ? null : newDue, Recurrence: recurrence, Reminders: isRolling ? null : TaskReminders.ToRepeating(task.Reminders, newDue, zone), Clear: hasOtherStart ? ["start"] : null);
    }

    /// <param name="time">Wall-clock time here. Null takes every reminder away.</param>
    /// <inheritdoc cref="SetRecurrence"/>
    public static TaskChangeRequest SetReminder(TaskDetail task, DateTime? time, TimeZoneInfo zone, bool isRolling = false) => new(Reminders: time is { } at
        ? [TaskReminders.ToDraft(at, task.Summary.IsRecurring && !isRolling ? task.Summary.Due ?? task.Summary.Start : null, zone)] : []);
}
