using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What a change makes of a task. Shows it before the server has answered, and finds out whether two changes collide.</summary>
public static class TaskEdit
{
    private const int LongestTitle = 255;

    /// <summary>One line of a length the server accepts. Pasted text can have more of both.</summary>
    public static string CleanTitle(string text)
    {
        var line = string.Join(' ', string.Concat(text.Select(character => char.IsControl(character) ? ' ' : character)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var length = line.Length <= LongestTitle ? line.Length : char.IsHighSurrogate(line[LongestTitle - 1]) ? LongestTitle - 1 : LongestTitle;
        return line[..length].TrimEnd();
    }

    public static bool IsDone(TaskSummary task) => task.IsCompleted || task.Status == "cancelled";

    public static TaskSummary Complete(TaskSummary task, bool isCompleted, DateTimeOffset now) => task with
    {
        IsCompleted = isCompleted, Status = isCompleted ? "completed" : "notStarted", CompletedAt = isCompleted ? now : null
    };

    public static TaskSummary Apply(TaskSummary task, TaskChangeRequest change)
    {
        var clear = change.Clear ?? [];
        return task with
        {
            Title = change.Title ?? task.Title,
            Importance = change.Importance ?? task.Importance,
            Start = clear.Contains("start") ? null : change.Start ?? task.Start,
            Due = clear.Contains("due") ? null : change.Due ?? task.Due,
            IsRecurring = !clear.Contains("recurrence") && (change.Recurrence is not null || task.IsRecurring),
            HasReminder = change.Reminders is { } reminders ? reminders.Count > 0 : task.HasReminder,
            HasNotes = change.Notes is { } notes ? notes.Length > 0 : task.HasNotes,
            StepCount = change.Steps?.Count ?? task.StepCount,
            CompletedStepCount = change.Steps?.Count(step => step.IsCompleted) ?? task.CompletedStepCount,
            MyDay = clear.Contains("myDay") ? null : change.MyDay ?? task.MyDay,
            SortOrder = clear.Contains("sortOrder") ? null : change.SortOrder ?? task.SortOrder
        };
    }

    public static TaskDetail Apply(TaskDetail task, TaskChangeRequest change) => task with
    {
        Summary = Apply(task.Summary, change),
        Notes = change.Notes ?? task.Notes,
        Steps = change.Steps ?? task.Steps,
        Reminders = change.Reminders is { } reminders ? [.. reminders.Select(reminder => ToSummary(reminder, task.Reminders))] : task.Reminders,
        Recurrence = change.Clear?.Contains("recurrence") == true ? null : change.Recurrence ?? task.Recurrence
    };

    /// <summary>
    /// Whether everything a change touches is still as the person saw it. Then it can go ahead, although something else of the task
    /// was changed meanwhile.
    /// </summary>
    public static bool FitsOn(TaskChangeRequest change, TaskDetail seen, TaskDetail now)
    {
        var clear = change.Clear ?? [];
        var (old, current) = (seen.Summary, now.Summary);
        return (change.Title is null || old.Title == current.Title)
            && (change.Notes is null || (seen.Notes ?? "") == (now.Notes ?? ""))
            && (change.Steps is null || seen.Steps.SequenceEqual(now.Steps))
            && (change.Importance is null || old.Importance == current.Importance)
            && ((change.Start is null && !clear.Contains("start")) || old.Start == current.Start)
            && ((change.Due is null && !clear.Contains("due")) || old.Due == current.Due)
            && (change.Reminders is null || seen.Reminders.SequenceEqual(now.Reminders))
            && ((change.Recurrence is null && !clear.Contains("recurrence")) || AreSame(seen.Recurrence, now.Recurrence));
    }

    /// <summary>A record compares its lists by reference, and every answer has new ones.</summary>
    private static bool AreSame(Recurrence? one, Recurrence? other) =>
        Flatten(one) == Flatten(other) && (one?.Pattern?.DaysOfWeek ?? []).SequenceEqual(other?.Pattern?.DaysOfWeek ?? []);

    private static Recurrence? Flatten(Recurrence? recurrence) =>
        recurrence is { Pattern: { } pattern } ? recurrence with { Pattern = pattern with { DaysOfWeek = null } } : recurrence;

    private static ReminderSummary ToSummary(ReminderDraft draft, IReadOnlyList<ReminderSummary> known) =>
        known.FirstOrDefault(reminder => reminder.Key == draft.Key) ?? new(draft.Key ?? "", "display", draft.MinutesBefore, FromEnd: false, draft.At);
}
