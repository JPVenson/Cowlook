using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// The time of a reminder. Once is a fixed time. A task that repeats needs a distance from its due date instead, so that every
/// occurrence reminds.
/// </summary>
public static class TaskReminders
{
    /// <summary>When a reminder comes up here, or null if nothing says when.</summary>
    public static DateTime? TimeOf(ReminderSummary reminder, EventTime? due, EventTime? start, TimeZoneInfo zone)
    {
        if (reminder.At is { } at)
        {
            return TimeZoneInfo.ConvertTime(at, zone).DateTime;
        }

        var anchor = due ?? start;
        var from = TaskDates.LocalOf(anchor, zone) ?? anchor?.Date?.ToDateTime(default);
        return reminder.MinutesBefore is { } minutes ? from?.AddMinutes(-minutes) : null;
    }

    /// <param name="time">Wall-clock time here.</param>
    /// <param name="due">For a task that repeats, otherwise null.</param>
    public static ReminderDraft ToDraft(DateTime time, EventTime? due, TimeZoneInfo zone)
    {
        var from = TaskDates.LocalOf(due, zone) ?? due?.Date?.ToDateTime(default);
        return from is { } anchor
            ? new(MinutesBefore: (int)(anchor - time).TotalMinutes)
            : new(At: new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), zone.GetUtcOffset(time)));
    }

    /// <summary>The reminders of a task that loses its date: distances become fixed times. Null if nothing has to change.</summary>
    public static IReadOnlyList<ReminderDraft>? ToFixed(IReadOnlyList<ReminderSummary> reminders, EventTime? due, TimeZoneInfo zone) =>
        reminders.All(reminder => reminder.MinutesBefore is null) ? null
            : [.. reminders.Select(reminder => reminder.At is null && TimeOf(reminder, due, null, zone) is { } time ? ToDraft(time, null, zone) : new ReminderDraft(reminder.Key))];

    /// <summary>The reminders of a task that begins to repeat: fixed times become distances. Null if nothing has to change.</summary>
    public static IReadOnlyList<ReminderDraft>? ToRepeating(IReadOnlyList<ReminderSummary> reminders, EventTime due, TimeZoneInfo zone) =>
        reminders.All(reminder => reminder.At is null) ? null
            : [.. reminders.Select(reminder => TimeOf(reminder, due, null, zone) is { } time && reminder.At is not null ? ToDraft(time, due, zone) : new ReminderDraft(reminder.Key))];
}
