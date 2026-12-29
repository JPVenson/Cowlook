using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Graph;

/// <summary>What Microsoft To Do has to be told about a task, apart from its steps, which are entries of their own.</summary>
internal static class TaskWriter
{
    /// <summary>The same task gives the same members, so that two of them can be compared. Null for what a task does not have.</summary>
    public static JsonObject Write(CalendarTask task)
    {
        var reminder = task.Reminders.Select(reminder => TimeOf(reminder, task)).OfType<Instant>().Select(time => (Instant?)time).FirstOrDefault();
        return new()
        {
            ["title"] = task.Title,
            ["body"] = new JsonObject { ["contentType"] = "text", ["content"] = TaskNotes.Split(task.Description).Notes ?? "" },
            ["startDateTime"] = WriteDay(task.Start),
            ["dueDateTime"] = WriteDay(task.Due),
            ["status"] = task.Status switch { TaskProgress.InProgress => "inProgress", TaskProgress.NotStarted => "notStarted", _ => "completed" },
            ["importance"] = task.Priority switch { >= 1 and <= 4 => "high", >= 6 => "low", _ => "normal" },
            ["categories"] = new JsonArray([.. task.Categories.Select(category => (JsonNode)category)]),
            ["isReminderOn"] = reminder is not null,
            ["reminderDateTime"] = reminder is { } time ? WriteTime(time.InUtc().LocalDateTime) : null,
            ["recurrence"] = task is { Recurrence: { } recurrence, AnchorStart: { } anchor } ? RecurrenceMap.ToJson(recurrence, anchor, "UTC") : null
        };
    }

    /// <summary>The members that differ. What nobody has changed is not sent, because the service keeps more about it than cowlook knows.</summary>
    public static JsonObject Compare(CalendarTask before, CalendarTask after)
    {
        var (old, now) = (Write(before), Write(after));
        var changed = new JsonObject();
        foreach (var (name, value) in now)
        {
            // A repetition begins at the day of its task, so the two go together.
            var goesAlong = name == "recurrence" && value is not null && (changed.ContainsKey("dueDateTime") || changed.ContainsKey("startDateTime"));
            if (goesAlong || !JsonNode.DeepEquals(old[name], value))
            {
                changed[name] = value?.DeepClone();
            }
        }

        return changed;
    }

    /// <summary>A distance from a day without a zone counts from midnight in UTC. cowlook sends times to such a list, so this is for tasks that come from another one.</summary>
    private static Instant? TimeOf(Reminder reminder, CalendarTask task) =>
        reminder.At ?? ((reminder.Anchor == ReminderAnchor.Start ? task.Start ?? task.Due : task.Due ?? task.Start) is { } anchor && reminder.Offset is { } offset ? anchor.CoarseInstant + offset : null);

    /// <summary>The service knows days only.</summary>
    private static JsonObject? WriteDay(EventTime? time) => time is null ? null : WriteTime(time.Date.AtMidnight());

    private static JsonObject WriteTime(LocalDateTime time) => new() { ["dateTime"] = LocalDateTimePattern.GeneralIso.Format(time), ["timeZone"] = "UTC" };
}
