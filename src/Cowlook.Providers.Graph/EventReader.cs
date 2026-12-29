using System.Globalization;
using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Providers.Graph;

/// <summary>
/// Makes the calendar text of an event as Microsoft Graph describes it (architecture/13, 8.6 to 8.9). Everything in cowlook works with
/// that text, so the rest of the program does not know where an event comes from.
/// </summary>
internal sealed class EventReader(string address, ITimeZoneCatalog zones)
{
    private const string Custom = "tzone://Microsoft/Custom";

    /// <param name="item">A single event, or a series with its changed and its cancelled occurrences.</param>
    public string Read(JsonObject item)
    {
        var start = ReadTime(item, "start");
        var text = new CalendarText();
        text.Line("BEGIN:VCALENDAR");
        text.Line("VERSION:2.0");
        text.Line("PRODID:-//cowlook//Microsoft Graph//EN");
        if (start is { Kind: TimeKind.Zoned, ZoneSource: not ZoneSource.FixedOffsetFallback })
        {
            text.Raw(zones.BuildVTimeZone(start.Zone!.Id, start.CoarseInstant));
        }

        var uid = (string?)item["iCalUId"] ?? (string?)item["id"] ?? "";
        Write(text, item, uid, start, null);
        foreach (var exception in (item["exceptionOccurrences"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (ReadOriginalStart(exception, start) is { } original)
            {
                Write(text, exception, uid, start, original);
            }
        }

        text.Line("END:VCALENDAR");
        return text.ToString();
    }

    /// <summary>Where an occurrence would be if nobody had moved it, in the kind and zone of its series.</summary>
    public static EventTime? ReadOriginalStart(JsonObject occurrence, EventTime series)
    {
        if (OffsetDateTimePattern.ExtendedIso.Parse((string?)occurrence["originalStart"] ?? "") is not { Success: true, Value: var original })
        {
            return null;
        }

        // A date is at midnight, in UTC or in the zone of whoever has made the series.
        return series.Kind == TimeKind.Date ? EventTime.AllDay((original.ToInstant() + Duration.FromHours(12)).InUtc().Date) : series.WithInstant(original.ToInstant());
    }

    public EventTime ReadTime(JsonObject item, string name)
    {
        var time = item[name] as JsonObject;
        if (LocalDateTimePattern.ExtendedIso.Parse((string?)time?["dateTime"] ?? "") is not { Success: true, Value: var local })
        {
            throw new ProviderException(ProviderErrorKind.ProtocolViolation, "An event has no time.");
        }

        var instant = (string?)time!["timeZone"] is { } given and not ("UTC" or "Etc/UTC") ? local.InZoneLeniently(zones.Resolve(given, null).Zone).ToInstant() : local.InUtc().ToInstant();
        var zone = FindZone(item);
        if ((bool?)item["isAllDay"] == true)
        {
            // Usually midnight in UTC, whatever the zone is.
            return EventTime.AllDay(local.TimeOfDay == LocalTime.Midnight ? local.Date : instant.InZone(zone?.Zone ?? DateTimeZone.Utc).Date);
        }

        return zone is null ? EventTime.Utc(instant) : EventTime.Zoned(instant.InZone(zone.Zone).LocalDateTime, zone.Zone, zone.Zone.Id, zone.Source);
    }

    /// <summary>The zone in which the event was made. The end of an event has the one of its start here.</summary>
    private ZoneResolution? FindZone(JsonObject item)
    {
        var name = new[] { (string?)item["originalStartTimeZone"], (string?)(item["recurrence"] as JsonObject)?["range"]?["recurrenceTimeZone"] }
            .FirstOrDefault(name => !string.IsNullOrEmpty(name) && name != Custom);
        return name is null or "UTC" or "Etc/UTC" ? null : zones.Resolve(name, null) is { Source: not ZoneSource.FixedOffsetFallback } zone ? zone : null;
    }

    private void Write(CalendarText text, JsonObject item, string uid, EventTime series, EventTime? original)
    {
        var (start, end) = (ReadTime(item, "start"), ReadTime(item, "end"));
        text.Line("BEGIN:VEVENT");
        text.Text("UID", uid);
        if (original is not null)
        {
            text.Time("RECURRENCE-ID", original);
        }

        var changed = ReadInstant(item, "lastModifiedDateTime");
        text.Line($"DTSTAMP:{CalendarText.Utc(changed ?? ReadInstant(item, "createdDateTime") ?? NodaConstants.UnixEpoch)}");
        if (ReadInstant(item, "createdDateTime") is { } created)
        {
            text.Line($"CREATED:{CalendarText.Utc(created)}");
        }

        if (changed is { } last)
        {
            text.Line($"LAST-MODIFIED:{CalendarText.Utc(last)}");
        }

        text.Time("DTSTART", start);
        text.Time("DTEND", end);
        text.Text("SUMMARY", (string?)item["subject"]);
        text.Text("LOCATION", (string?)(item["location"] as JsonObject)?["displayName"]);
        text.Text("DESCRIPTION", ((string?)(item["body"] as JsonObject)?["content"])?.Trim());
        if ((item["categories"] as JsonArray ?? []).Select(category => (string?)category).OfType<string>().ToArray() is { Length: > 0 } categories)
        {
            text.Line($"CATEGORIES:{string.Join(',', categories.Select(CalendarText.Escape))}");
        }

        if ((string?)item["sensitivity"] is ("private" or "confidential") and { } sensitivity)
        {
            text.Line($"CLASS:{sensitivity.ToUpperInvariant()}");
        }

        var showAs = (string?)item["showAs"];
        text.Line($"TRANSP:{(showAs == "free" ? "TRANSPARENT" : "OPAQUE")}");
        text.Line($"X-MICROSOFT-CDO-BUSYSTATUS:{(showAs switch { "free" => "FREE", "tentative" => "TENTATIVE", "oof" => "OOF", "workingElsewhere" => "WORKINGELSEWHERE", _ => "BUSY" })}");
        if ((bool?)item["isCancelled"] == true)
        {
            text.Line("STATUS:CANCELLED");
        }

        if ((string?)(item["onlineMeeting"] as JsonObject)?["joinUrl"] is { Length: > 0 } join)
        {
            text.Line($"X-MICROSOFT-SKYPETEAMSMEETINGURL:{join}");
        }

        if (original is null && item["recurrence"] is JsonObject recurrence)
        {
            text.Line($"RRULE:{RecurrenceMap.ToRule(recurrence, series)}");
            foreach (var date in ReadCancelled(item))
            {
                text.Time("EXDATE", series.WithLocal(date + series.Nominal.TimeOfDay));
            }
        }

        WritePeople(text, item);
        if ((bool?)item["isReminderOn"] == true)
        {
            text.Line("BEGIN:VALARM");
            text.Line("ACTION:DISPLAY");
            text.Line("DESCRIPTION:Reminder");
            text.Line($"TRIGGER:-PT{Math.Max(0, (int?)item["reminderMinutesBeforeStart"] ?? 0)}M");
            text.Line("END:VALARM");
        }

        text.Line("END:VEVENT");
    }

    /// <summary>An event without attendees is nobody's meeting, although the service names an organiser for each.</summary>
    private void WritePeople(CalendarText text, JsonObject item)
    {
        var attendees = (item["attendees"] as JsonArray ?? []).OfType<JsonObject>().Select(attendee => (Json: attendee, Person: ReadPerson(attendee))).Where(attendee => attendee.Person.Address.Length != 0).ToList();
        var organizer = item["organizer"] is JsonObject person ? ReadPerson(person) : default;
        var isMine = (bool?)item["isOrganizer"] != false;
        if (attendees.Count == 0 && isMine)
        {
            return;
        }

        // The mailbox has one address here, whatever alias somebody has written to or it organises with.
        var organizerAddress = isMine || string.IsNullOrEmpty(organizer.Address) ? address : organizer.Address;
        text.Line($"ORGANIZER{NameOf(organizer.Name)}:mailto:{organizerAddress}");
        foreach (var (json, (attendee, name)) in attendees.Where(attendee => !attendee.Person.Address.Equals(organizerAddress, StringComparison.OrdinalIgnoreCase)))
        {
            var isMe = attendee.Equals(address, StringComparison.OrdinalIgnoreCase);
            WriteAttendee(attendee, name, (string?)json["type"], (string?)((isMe ? item["responseStatus"] : json["status"]) as JsonObject)?["response"]);
        }

        if (!isMine && attendees.TrueForAll(attendee => !attendee.Person.Address.Equals(address, StringComparison.OrdinalIgnoreCase)))
        {
            WriteAttendee(address, null, "required", (string?)(item["responseStatus"] as JsonObject)?["response"]);
        }

        void WriteAttendee(string attendee, string? name, string? type, string? response) => text.Line(
            $"ATTENDEE{NameOf(name)};CUTYPE={(type == "resource" ? "RESOURCE" : "INDIVIDUAL")};ROLE={(type == "optional" ? "OPT-PARTICIPANT" : "REQ-PARTICIPANT")}"
            + $";PARTSTAT={response switch { "accepted" or "organizer" => "ACCEPTED", "tentativelyAccepted" => "TENTATIVE", "declined" => "DECLINED", _ => "NEEDS-ACTION" }};RSVP=TRUE:mailto:{attendee}");

        static string NameOf(string? name) => string.IsNullOrWhiteSpace(name) ? "" : $";CN={CalendarText.Quote(name)}";
    }

    private static (string Address, string? Name) ReadPerson(JsonObject json) =>
        json["emailAddress"] is JsonObject mail ? (((string?)mail["address"])?.Trim() ?? "", (string?)mail["name"]) : ("", null);

    /// <summary>Each one ends with the day on which the occurrence would have been, in the zone of the series.</summary>
    private static IEnumerable<LocalDate> ReadCancelled(JsonObject item) => (item["cancelledOccurrences"] as JsonArray ?? [])
        .Select(entry => (string?)entry ?? "").Select(entry => LocalDatePattern.Iso.Parse(entry[Math.Max(0, entry.Length - 10)..])).Where(date => date.Success).Select(date => date.Value);

    private static Instant? ReadInstant(JsonObject item, string name) =>
        DateTimeOffset.TryParse((string?)item[name], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) && time.Year > 1 ? Instant.FromDateTimeOffset(time) : null;
}
