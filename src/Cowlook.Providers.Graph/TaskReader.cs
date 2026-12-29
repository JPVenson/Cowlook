using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using NodaTime;
using NodaTime.Text;
using TaskStep = Cowlook.Contracts.TaskStep;

namespace Cowlook.Providers.Graph;

/// <summary>
/// Makes the calendar text of a task as Microsoft To Do describes it. Its days have no time and no zone, and its steps become the last lines of
/// the description, where cowlook keeps them (<see cref="TaskNotes"/>).
/// </summary>
internal sealed class TaskReader(ITimeZoneCatalog zones)
{
    public string Read(JsonObject item)
    {
        var (start, due) = (ReadDay(item, "startDateTime"), ReadDay(item, "dueDateTime"));
        var isDone = (string?)item["status"] == "completed";
        var text = new CalendarText();
        text.Line("BEGIN:VCALENDAR");
        text.Line("VERSION:2.0");
        text.Line("PRODID:-//cowlook//Microsoft Graph//EN");
        text.Line("BEGIN:VTODO");
        text.Text("UID", GraphCollection.IdOf(item));
        var changed = EventReader.ReadInstant(item, "lastModifiedDateTime");
        text.Line($"DTSTAMP:{CalendarText.Utc(changed ?? NodaConstants.UnixEpoch)}");
        if (EventReader.ReadInstant(item, "createdDateTime") is { } created)
        {
            text.Line($"CREATED:{CalendarText.Utc(created)}");
        }

        if (changed is { } last)
        {
            text.Line($"LAST-MODIFIED:{CalendarText.Utc(last)}");
        }

        text.Text("SUMMARY", (string?)item["title"]);
        text.Text("DESCRIPTION", TaskNotes.Join((string?)(item["body"] as JsonObject)?["content"], ReadSteps(item)));

        // A calendar text cannot say that a task begins after its end.
        start = due is not null && start > due ? null : start;
        foreach (var (name, day) in new[] { ("DTSTART", start), ("DUE", due) })
        {
            if (day is { } date)
            {
                text.Time(name, EventTime.AllDay(date));
            }
        }

        text.Line($"STATUS:{(isDone ? "COMPLETED" : (string?)item["status"] == "inProgress" ? "IN-PROCESS" : "NEEDS-ACTION")}");
        if (isDone)
        {
            text.Line("PERCENT-COMPLETE:100");
            text.Line($"COMPLETED:{CalendarText.Utc(ReadTime(item, "completedDateTime") ?? changed ?? NodaConstants.UnixEpoch)}");
        }

        if ((string?)item["importance"] is ("high" or "low") and { } importance)
        {
            text.Line($"PRIORITY:{(importance == "high" ? 1 : 9)}");
        }

        if ((item["categories"] as JsonArray ?? []).Select(category => (string?)category).OfType<string>().ToArray() is { Length: > 0 } categories)
        {
            text.Line($"CATEGORIES:{string.Join(',', categories.Select(CalendarText.Escape))}");
        }

        // What is done does not repeat any more. The service has made the next task by then.
        if (!isDone && item["recurrence"] is JsonObject recurrence && (start ?? due) is { } anchor)
        {
            text.Line($"RRULE:{RecurrenceMap.ToRule(recurrence, EventTime.AllDay(anchor))}");
        }

        if ((bool?)item["isReminderOn"] == true && ReadTime(item, "reminderDateTime") is { } reminder)
        {
            text.Line("BEGIN:VALARM");
            text.Line("ACTION:DISPLAY");
            text.Line("DESCRIPTION:Reminder");
            text.Line($"TRIGGER;VALUE=DATE-TIME:{CalendarText.Utc(reminder)}");
            text.Line("END:VALARM");
        }

        text.Line("END:VTODO");
        text.Line("END:VCALENDAR");
        return text.ToString();
    }

    public static IReadOnlyList<TaskStep> ReadSteps(JsonObject item) =>
        [.. (item["checklistItems"] as JsonArray ?? []).OfType<JsonObject>().Where(step => !string.IsNullOrWhiteSpace((string?)step["displayName"])).Select(step => new TaskStep(((string)step["displayName"]!).ReplaceLineEndings(" ").Trim(), (bool?)step["isChecked"] == true))];

    /// <summary>
    /// Usually midnight in UTC. Programs that write midnight of their own zone are at most twelve hours away from it, on either side.
    /// </summary>
    private static LocalDate? ReadDay(JsonObject item, string name) =>
        LocalDateTimePattern.ExtendedIso.Parse((string?)(item[name] as JsonObject)?["dateTime"] ?? "") is { Success: true, Value: var time } ? time.PlusHours(12).Date : null;

    private Instant? ReadTime(JsonObject item, string name)
    {
        var time = item[name] as JsonObject;
        return LocalDateTimePattern.ExtendedIso.Parse((string?)time?["dateTime"] ?? "") is not { Success: true, Value: var local } ? null
            : (string?)time!["timeZone"] is { } zone and not ("UTC" or "Etc/UTC") ? local.InZoneLeniently(zones.Resolve(zone, null).Zone).ToInstant() : local.InUtc().ToInstant();
    }
}
