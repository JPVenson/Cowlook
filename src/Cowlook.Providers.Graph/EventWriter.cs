using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Graph;

/// <summary>What Microsoft Graph has to be told about an event. The same event gives the same members, so that two of them can be compared.</summary>
internal sealed class EventWriter(ITimeZoneCatalog zones)
{
    /// <summary>What an attendee may change about the meeting of somebody else.</summary>
    private static readonly string[] Private = ["showAs", "sensitivity", "categories", "isReminderOn", "reminderMinutesBeforeStart"];

    public JsonObject Write(CalendarEvent item)
    {
        // The service has one reminder for each event, before the start. The first one it can express counts.
        var reminder = item.Reminders.Where(reminder => reminder is { Action: ReminderAction.Display, Anchor: ReminderAnchor.Start, Offset: { } offset } && offset <= Duration.Zero).Select(reminder => (int?)-reminder.Offset!.Value.TotalMinutes).FirstOrDefault();
        var json = new JsonObject
        {
            ["subject"] = item.Title,
            ["body"] = new JsonObject { ["contentType"] = "text", ["content"] = item.Description ?? "" },
            ["isAllDay"] = item.Start.Kind == TimeKind.Date,
            ["start"] = WriteTime(item.Start),
            ["end"] = WriteTime(item.End),
            ["location"] = new JsonObject { ["displayName"] = item.Location ?? "" },
            ["categories"] = new JsonArray([.. item.Categories.Select(category => (JsonNode)category)]),
            ["showAs"] = item.ShowAs switch { ShowAs.Free => "free", ShowAs.Tentative => "tentative", ShowAs.OutOfOffice => "oof", ShowAs.WorkingElsewhere => "workingElsewhere", _ => "busy" },
            ["sensitivity"] = item.Classification switch { Classification.Private => "private", Classification.Confidential => "confidential", _ => "normal" },
            ["isReminderOn"] = reminder is not null,
            ["attendees"] = new JsonArray([.. item.Attendees.Where(attendee => !attendee.Address.Equals(item.Organizer?.Address, StringComparison.OrdinalIgnoreCase)).Select(attendee => (JsonNode)new JsonObject
            {
                ["emailAddress"] = new JsonObject { ["address"] = attendee.Address, ["name"] = attendee.Name ?? attendee.Address },
                ["type"] = attendee.Kind is AttendeeKind.Resource or AttendeeKind.Room ? "resource" : attendee.Role == AttendeeRole.Required ? "required" : "optional"
            })])
        };
        if (reminder is { } minutes)
        {
            json["reminderMinutesBeforeStart"] = minutes;
        }

        if (item is { RecurrenceId: null, Recurrence: { } recurrence })
        {
            json["recurrence"] = RecurrenceMap.ToJson(recurrence, item.Start, ZoneOf(item.Start));
        }

        return json;
    }

    /// <summary>The members that differ. What nobody has changed is not sent, because the service keeps more about it than cowlook knows.</summary>
    /// <param name="isMine">False for the meeting of somebody else, where only the private side can be changed.</param>
    public JsonObject Compare(CalendarEvent before, CalendarEvent after, bool isMine)
    {
        var (old, now) = (Write(before), Write(after));
        var changed = new JsonObject();
        foreach (var (name, value) in now)
        {
            if (!JsonNode.DeepEquals(old[name], value) && (isMine || Private.Contains(name)))
            {
                changed[name] = value?.DeepClone();
            }
        }

        if (isMine && old["recurrence"] is not null && now["recurrence"] is null && after.RecurrenceId is null)
        {
            changed["recurrence"] = null;
        }

        // A start and an end belong together, and a series begins where its first event does.
        if (changed.ContainsKey("start") || changed.ContainsKey("end") || changed.ContainsKey("isAllDay"))
        {
            foreach (var name in new[] { "start", "end", "isAllDay", "recurrence" })
            {
                if (now[name] is { } value)
                {
                    changed[name] = value.DeepClone();
                }
            }
        }

        return changed;
    }

    private JsonObject WriteTime(EventTime time) => new() { ["dateTime"] = LocalDateTimePattern.GeneralIso.Format(time.Nominal), ["timeZone"] = ZoneOf(time) };

    /// <summary>The service knows every name of Windows and only some of the others.</summary>
    private string ZoneOf(EventTime time) => time is { Kind: TimeKind.Zoned, Zone: { } zone } ? zones.ToWindowsName(zone.Id) ?? zone.Id : "UTC";
}
