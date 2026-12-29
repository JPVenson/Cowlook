using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Text;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Reads the properties of a VEVENT or a VTODO.</summary>
internal static class ItemReader
{
    // Properties in which programs store the link to an online meeting, the standard one first.
    public static readonly string[] JoinProperties =
        ["CONFERENCE", "X-MICROSOFT-SKYPETEAMSMEETINGURL", "X-GOOGLE-CONFERENCE", "X-ZOOM-JOIN-URL", "X-MICROSOFT-ONLINEMEETINGEXTERNALLINK"];

    /// <returns>Null if the item has no UID, or an event has no start.</returns>
    public static CalendarItem? Read(ContentComponent component, ZoneTable zones)
    {
        var uid = component.Find("UID")?.Text.Trim();
        var recurrenceId = zones.ReadTime(component.Find("RECURRENCE-ID"));
        if (string.IsNullOrEmpty(uid) || (component.Find("RECURRENCE-ID") is not null && recurrenceId is null))
        {
            return null;
        }

        CalendarItem? item = component.Name == "VTODO" ? ReadTask(component, zones, uid) : ReadEvent(component, zones, uid);
        return item is null
            ? null
            : item with
            {
                RecurrenceId = recurrenceId,
                Title = component.Find("SUMMARY")?.Text ?? "",
                Description = component.Find("DESCRIPTION")?.Text,
                Classification = ReadClassification(component),
                Categories = ReadCategories(component),
                Reminders = [.. ReadAlarms(component, zones).Select(alarm => alarm.Reminder)],
                Recurrence = recurrenceId is null ? ReadRecurrence(component, zones, item.AnchorStart) : null,
                Organizer = component.Find("ORGANIZER") is { } organizer
                    ? new(ReadAddress(organizer.Value), ReadName(organizer), ReadSentBy(organizer))
                    : null,
                Attendees = [.. component.FindAll("ATTENDEE").Select(ReadAttendee)],
                Sequence = ReadNumber(component.Find("SEQUENCE")) ?? 0,
                StampedAt = CalendarValues.ReadInstant(component.Find("DTSTAMP")?.Value),
                CreatedAt = CalendarValues.ReadInstant(component.Find("CREATED")?.Value),
                LastModifiedAt = CalendarValues.ReadInstant(component.Find("LAST-MODIFIED")?.Value)
            };
    }

    public static string ReadAddress(string value)
    {
        value = value.Trim();
        return value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? Uri.UnescapeDataString(value[7..]).Trim() : value;
    }

    /// <summary>
    /// The reminders with the component each comes from. The key is the UID of the alarm, or a hash of what it does and
    /// where it stands.
    /// </summary>
    public static IEnumerable<(ContentComponent Component, Reminder Reminder)> ReadAlarms(ContentComponent item, ZoneTable zones)
    {
        var position = 0;
        foreach (var alarm in item.Components.Where(component => component.Name == "VALARM"))
        {
            var trigger = alarm.Find("TRIGGER");
            var action = alarm.Find("ACTION")?.Value.Trim().ToUpperInvariant();
            var offset = trigger is null ? null : CalendarValues.ReadDuration(trigger.Value);
            var at = trigger is null || offset is not null ? null : zones.ReadTime(trigger)?.CoarseInstant;
            position++;
            if (offset is null && at is null)
            {
                continue;
            }

            var key = alarm.Find("UID")?.Text.Trim();
            if (string.IsNullOrEmpty(key))
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
                    string.Create(CultureInfo.InvariantCulture, $"{action}\n{trigger!.Parameter("RELATED")}\n{trigger.Value}\n{position}")));
                key = Convert.ToHexStringLower(hash.AsSpan(0, 8));
            }

            var anchor = string.Equals(trigger!.Parameter("RELATED"), "END", StringComparison.OrdinalIgnoreCase)
                ? ReminderAnchor.End : ReminderAnchor.Start;
            yield return (alarm, new(key, action == "EMAIL" ? ReminderAction.Email : ReminderAction.Display, anchor, offset, at));
        }
    }

    public static Classification ReadClassification(ContentComponent component) =>
        component.Find("CLASS")?.Value.Trim().ToUpperInvariant() switch
        {
            null or "" or "PUBLIC" => Classification.Normal,
            "CONFIDENTIAL" => Classification.Confidential,

            // RFC 5545, 3.8.1.3: a value that is not known is treated as private.
            _ => Classification.Private
        };

    public static List<string> ReadCategories(ContentComponent component) =>
        [.. component.FindAll("CATEGORIES").SelectMany(line => ContentText.Split(line.Value, ','))
            .Select(part => ContentText.Unescape(part).Trim()).Where(name => name.Length != 0).Distinct(StringComparer.Ordinal)];

    public static ShowAs ReadShowAs(ContentComponent component)
    {
        switch (component.Find("X-MICROSOFT-CDO-BUSYSTATUS")?.Value.Trim().ToUpperInvariant())
        {
            case "FREE":
                return ShowAs.Free;
            case "TENTATIVE":
                return ShowAs.Tentative;
            case "BUSY":
                return ShowAs.Busy;
            case "OOF":
                return ShowAs.OutOfOffice;
            case "WORKINGELSEWHERE":
                return ShowAs.WorkingElsewhere;
            default:
                return string.Equals(component.Find("TRANSP")?.Value.Trim(), "TRANSPARENT", StringComparison.OrdinalIgnoreCase)
                    ? ShowAs.Free : ShowAs.Busy;
        }
    }

    public static EventStatus ReadEventStatus(ContentComponent component) =>
        component.Find("STATUS")?.Value.Trim().ToUpperInvariant() switch
        {
            "TENTATIVE" => EventStatus.Tentative,
            "CANCELLED" or "CANCELED" => EventStatus.Cancelled,
            _ => EventStatus.Confirmed
        };

    public static RecurrenceSpec? ReadRecurrence(ContentComponent component, ZoneTable zones, EventTime? start)
    {
        var rules = component.FindAll("RRULE").Select(line => line.Value.Trim()).ToList();
        var extraLines = component.FindAll("RDATE").ToList();
        if (start is null || (rules.Count == 0 && extraLines.Count == 0))
        {
            return null;
        }

        var rule = rules.Count == 0 ? null : RecurrenceRule.Parse(rules[0]);
        var hasUnsupportedParts = rules.Count > 1 || (rules.Count == 1 && rule is null) || component.Find("EXRULE") is not null
            || extraLines.Any(line => line.Value.Contains('/', StringComparison.Ordinal));
        var (pattern, range) = rule is null || hasUnsupportedParts ? (null, null) : PatternMapper.FromRule(rule, start);
        return new(pattern, range, rules, [.. extraLines.SelectMany(zones.ReadTimes)],
            [.. component.FindAll("EXDATE").SelectMany(zones.ReadTimes)], hasUnsupportedParts);
    }

    private static CalendarEvent? ReadEvent(ContentComponent component, ZoneTable zones, string uid)
    {
        if (zones.ReadTime(component.Find("DTSTART")) is not { } start)
        {
            return null;
        }

        var (end, duration) = ReadEnd(component, zones, "DTEND", start);
        return new()
        {
            Uid = uid,
            Start = start,
            End = end ?? (start.Kind == TimeKind.Date ? EventTime.AllDay(start.Date.PlusDays(1)) : start),
            NominalDuration = duration,
            Location = component.Find("LOCATION")?.Text,
            Status = ReadEventStatus(component),
            ShowAs = ReadShowAs(component),
            JoinUrl = JoinProperties.Select(name => component.Find(name)?.Text.Trim())
                .Append(component.Find("URL")?.Value.Trim()).FirstOrDefault(IsWebLink),
            Attachments = [.. component.FindAll("ATTACH").Select(ReadAttachment)]
        };
    }

    private static CalendarTask ReadTask(ContentComponent component, ZoneTable zones, string uid)
    {
        var start = zones.ReadTime(component.Find("DTSTART"));
        var (due, duration) = ReadEnd(component, zones, "DUE", start);
        var completedAt = CalendarValues.ReadInstant(component.Find("COMPLETED")?.Value);
        var percent = ReadNumber(component.Find("PERCENT-COMPLETE"));
        return new()
        {
            Uid = uid,
            Start = start,
            Due = due,
            NominalDuration = duration,
            CompletedAt = completedAt,
            PercentComplete = percent is null ? null : Math.Clamp(percent.Value, 0, 100),
            Priority = Math.Clamp(ReadNumber(component.Find("PRIORITY")) ?? 0, 0, 9),
            Status = component.Find("STATUS")?.Value.Trim().ToUpperInvariant() switch
            {
                "COMPLETED" => TaskProgress.Completed,
                "IN-PROCESS" => TaskProgress.InProgress,
                "CANCELLED" or "CANCELED" => TaskProgress.Cancelled,
                "NEEDS-ACTION" => TaskProgress.NotStarted,

                // Without a status the other two properties tell how far it is.
                _ when completedAt is not null || percent >= 100 => TaskProgress.Completed,
                _ => percent > 0 ? TaskProgress.InProgress : TaskProgress.NotStarted
            }
        };
    }

    private static (EventTime? End, Period? Duration) ReadEnd(
        ContentComponent component, ZoneTable zones, string property, EventTime? start)
    {
        if (zones.ReadTime(component.Find(property)) is { } end)
        {
            // Dates and times cannot be compared, and an event cannot end before it starts.
            var isUsable = property == "DUE" || start is null
                || ((end.Kind == TimeKind.Date) == (start.Kind == TimeKind.Date)
                    && (end.Kind == TimeKind.Floating) == (start.Kind == TimeKind.Floating) && end.CoarseInstant > start.CoarseInstant);
            return isUsable ? (end, null) : (null, null);
        }

        return start is not null && component.Find("DURATION") is { } line
            && CalendarValues.ReadPeriod(line.Value, out var sign) is { } duration && sign > 0
            ? (start.Plus(duration), duration)
            : (null, null);
    }

    private static Attendee ReadAttendee(ContentLine line) => new(
        ReadAddress(line.Value),
        ReadName(line),
        line.Parameter("ROLE")?.ToUpperInvariant() switch
        {
            "OPT-PARTICIPANT" => AttendeeRole.Optional,
            "NON-PARTICIPANT" => AttendeeRole.Informational,
            _ => AttendeeRole.Required
        },
        line.Parameter("CUTYPE")?.ToUpperInvariant() switch
        {
            null or "INDIVIDUAL" => AttendeeKind.Individual,
            "GROUP" => AttendeeKind.Group,
            "RESOURCE" => AttendeeKind.Resource,
            "ROOM" => AttendeeKind.Room,
            _ => AttendeeKind.Unknown
        },
        line.Parameter("PARTSTAT")?.ToUpperInvariant() switch
        {
            "ACCEPTED" => ResponseStatus.Accepted,
            "TENTATIVE" => ResponseStatus.Tentative,
            "DECLINED" => ResponseStatus.Declined,
            "DELEGATED" => ResponseStatus.Delegated,
            _ => ResponseStatus.NeedsAction
        },
        string.Equals(line.Parameter("RSVP"), "TRUE", StringComparison.OrdinalIgnoreCase),
        ReadSentBy(line));

    private static string? ReadName(ContentLine line) => line.Parameter("CN") is { Length: > 0 } name ? name : null;

    private static string? ReadSentBy(ContentLine line) => line.Parameter("SENT-BY") is { } value ? ReadAddress(value) : null;

    private static int? ReadNumber(ContentLine? line) =>
        int.TryParse(line?.Value.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;

    public static AttachmentRef ReadAttachment(ContentLine line)
    {
        var isInline = string.Equals(line.Parameter("VALUE"), "BINARY", StringComparison.OrdinalIgnoreCase)
            || line.Parameter("ENCODING") is not null;
        return new(!isInline && IsWebLink(line.Value.Trim()) ? line.Value.Trim() : null, line.Parameter("FMTTYPE"),
            line.Parameter("FILENAME") ?? line.Parameter("X-FILENAME") ?? line.Parameter("X-ORACLE-FILENAME"),
            isInline ? line.Value.Length / 4L * 3 : null, isInline ? NameOf(line) : null);
    }

    /// <summary>A name for a file inside of the text that stays the same as long as the file does.</summary>
    public static string NameOf(ContentLine attachment) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(attachment.Value)))[..24];

    public static bool IsWebLink(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
