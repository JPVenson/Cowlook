using System.Globalization;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;
using Cowlook.Providers.Dav.Zones;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>
/// Writes fields of one VEVENT or VTODO. A field that already has the value keeps its line. The rule of a series is written
/// by <see cref="SeriesEditor"/>.
/// </summary>
internal sealed class ItemWriter(ContentComponent calendar, ContentComponent component, ZoneTable zones)
{
    private bool IsTask => component.Name == "VTODO";

    private string EndProperty => IsTask ? "DUE" : "DTEND";

    /// <returns>Whether attendees have to be told: the time, the place or the status changed.</returns>
    public bool Apply(ItemPatch patch, CalendarItem? current, EditContext context)
    {
        var isRelevant = ApplyTimes(patch, current);
        if (patch.Title is { } title)
        {
            SetText("SUMMARY", title.Value);
        }

        if (patch.Location is { } location)
        {
            isRelevant |= SetText("LOCATION", location.Value);
        }

        if (patch.Description is { } description && SetText("DESCRIPTION", description.Value))
        {
            component.RemoveAll("X-ALT-DESC");
        }

        if (patch.Classification is { } classification && classification != ItemReader.ReadClassification(component))
        {
            Set("CLASS", classification switch
            {
                Classification.Private => "PRIVATE",
                Classification.Confidential => "CONFIDENTIAL",
                _ => "PUBLIC"
            });
        }

        if (patch.EventStatus is { } status && status != ItemReader.ReadEventStatus(component))
        {
            Set("STATUS", status.ToString().ToUpperInvariant());
            isRelevant = true;
        }

        if (patch.Categories is { } categories && !categories.SequenceEqual(ItemReader.ReadCategories(component), StringComparer.Ordinal))
        {
            component.RemoveAll("CATEGORIES");
            if (categories.Count != 0)
            {
                component.Add(ContentLine.Create("CATEGORIES", string.Join(',', categories.Select(ContentText.Escape))));
            }
        }

        isRelevant |= ApplyLinks(patch);
        ApplyShowAs(patch.ShowAs);
        ApplyProgress(patch, context);
        ApplyReminders(patch.Reminders, context);
        ApplyAttendees(patch);
        return isRelevant;
    }

    /// <summary>SOGo takes the quotes from a parameter and cuts it at the next sign with a meaning.</summary>
    private static string? ToPlainName(string? name) =>
        string.Join(' ', (name ?? "").Split([';', ',', ':', '"', ' '], StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } plain ? plain : null;

    /// <returns>Whether people who are invited have to know.</returns>
    private bool ApplyLinks(ItemPatch patch)
    {
        var isRelevant = false;
        if (patch.JoinUrl is { } join)
        {
            component.RemoveAll(ItemReader.JoinProperties);
            if (join.Value is { } address)
            {
                component.Add(ContentLine.Create("CONFERENCE", address, ContentParameter.Create("VALUE", "URI"), ContentParameter.Create("FEATURE", "AUDIO,VIDEO")));
            }

            isRelevant = true;
        }

        if (patch.Links is { } links)
        {
            var known = component.FindAll("ATTACH").Select(line => (Line: line, ItemReader.ReadAttachment(line).Uri)).Where(entry => entry.Uri is not null).ToList();
            foreach (var (line, _) in known.Where(entry => links.All(link => link.Address != entry.Uri)))
            {
                component.Remove(line);
                isRelevant = true;
            }

            foreach (var link in links.Where(link => known.TrueForAll(entry => entry.Uri != link.Address)))
            {
                component.Add(ContentLine.Create("ATTACH", link.Address, ToPlainName(link.Name) is { } name ? [ContentParameter.Create("FILENAME", name)] : []));
                isRelevant = true;
            }
        }

        return isRelevant;
    }

    /// <summary>Writes a time with the zone it has and adds the definition of the zone if it is missing.</summary>
    public void SetTime(string name, EventTime? time)
    {
        if (time is null)
        {
            component.RemoveAll(name);
            return;
        }

        if (zones.ReadTime(component.Find(name)) is not { } current || !IsSame(current, time))
        {
            component.Set(CreateTimeLine(name, time));
        }
    }

    public ContentLine CreateTimeLine(string name, EventTime time)
    {
        switch (time.Kind)
        {
            case TimeKind.Date:
                return ContentLine.Create(name, CalendarValues.FormatDate(time.Date), ContentParameter.Create("VALUE", "DATE"));
            case TimeKind.Zoned:
                // A zone that only the object knows keeps its name. Everything else is written with its IANA id.
                var isOwn = time.ZoneSource is ZoneSource.EmbeddedDefinition or ZoneSource.FixedOffsetFallback;
                var id = isOwn ? time.SourceZoneId! : time.Zone!.Id;
                if (!isOwn)
                {
                    DefineZone(id, time.Instant!.Value);
                }

                return ContentLine.Create(name, CalendarValues.FormatLocal(time.Nominal), ContentParameter.Create("TZID", id));
            default:
                return ContentLine.Create(name, CalendarValues.FormatTime(time));
        }
    }

    public void Set(string name, string value) =>
        component.Set(component.Find(name)?.WithValue(value) ?? ContentLine.Create(name, value));

    public static bool IsSame(EventTime left, EventTime right) =>
        left.Kind == right.Kind && left.Nominal == right.Nominal && Equals(left.Zone, right.Zone);

    private void DefineZone(string id, Instant earliest)
    {
        if (calendar.Components.Any(item => item.Name == "VTIMEZONE" && item.Find("TZID")?.Value.Trim() == id))
        {
            return;
        }

        calendar.InsertBefore(calendar.Components.FirstOrDefault(CalendarObject.IsItem), TimeZoneCatalog.BuildComponent(id, earliest));
    }

    private bool ApplyTimes(ItemPatch patch, CalendarItem? current)
    {
        if (patch.Start is null && patch.End is null)
        {
            return false;
        }

        // An event has the start in its anchor. A task may have a due time only, so its own members are read.
        var task = current as CalendarTask;
        var start = patch.Start is { } newStart ? newStart.Value : IsTask ? task?.Start : current?.AnchorStart;
        var end = patch.End is { } newEnd ? newEnd.Value : IsTask ? task?.Due : current?.AnchorEnd;
        Check(start, end);
        var before = (component.Find("DTSTART")?.Raw, component.Find(EndProperty)?.Raw, component.Find("DURATION")?.Raw);
        SetTime("DTSTART", start);
        if (component.Find("DURATION") is not null && current?.NominalDuration is not null && start is not null
            && Equals(end, start.Plus(current.NominalDuration)))
        {
            // The length is the same, so it may stay a duration.
        }
        else
        {
            component.RemoveAll("DURATION");
            SetTime(EndProperty, end);
        }

        return before != (component.Find("DTSTART")?.Raw, component.Find(EndProperty)?.Raw, component.Find("DURATION")?.Raw);
    }

    private void Check(EventTime? start, EventTime? end)
    {
        if ((start is null && !IsTask) || (start is not null && end is not null && !IsOrdered(start, end)))
        {
            throw new CalendarEditException(CalendarEditProblem.InvalidTimes);
        }
    }

    private bool IsOrdered(EventTime start, EventTime end)
    {
        var haveSameKind = (start.Kind == TimeKind.Date) == (end.Kind == TimeKind.Date)
            && (start.Kind == TimeKind.Floating) == (end.Kind == TimeKind.Floating);

        // The end of an event is exclusive, so a day needs the next day. A task may be due on the day it starts.
        return haveSameKind && (start.Kind == TimeKind.Date && !IsTask
            ? end.Date > start.Date
            : end.CoarseInstant >= start.CoarseInstant);
    }

    private bool SetText(string name, string? text)
    {
        var line = component.Find(name);
        if (string.IsNullOrEmpty(text))
        {
            component.RemoveAll(name);
            return line is not null;
        }

        if (line?.Text == text.ReplaceLineEndings("\n"))
        {
            return false;
        }

        // ALTREP points to another form of the old text.
        component.Set(line?.WithValue(ContentText.Escape(text)).WithoutParameter("ALTREP") ?? ContentLine.CreateText(name, text));
        return true;
    }

    private void ApplyShowAs(ShowAs? showAs)
    {
        if (showAs is not { } value || value == ShowAs.Unknown
            || (value == ItemReader.ReadShowAs(component) && (value != ShowAs.Free || component.Find("TRANSP") is not null)))
        {
            return;
        }

        Set("TRANSP", value == ShowAs.Free ? "TRANSPARENT" : "OPAQUE");
        if (value is not (ShowAs.Free or ShowAs.Busy) || component.Find("X-MICROSOFT-CDO-BUSYSTATUS") is not null)
        {
            Set("X-MICROSOFT-CDO-BUSYSTATUS", value switch
            {
                ShowAs.OutOfOffice => "OOF",
                _ => value.ToString().ToUpperInvariant()
            });
        }
    }

    private void ApplyProgress(ItemPatch patch, EditContext context)
    {
        if (patch.Priority is { } priority && (component.Find("PRIORITY") is not null || priority != 0))
        {
            Set("PRIORITY", Math.Clamp(priority, 0, 9).ToString(CultureInfo.InvariantCulture));
        }

        if (patch.PercentComplete is { } percent)
        {
            SetPercent(percent.Value);
        }

        switch (patch.TaskProgress)
        {
            case null:
                return;
            case TaskProgress.Completed:
                Set("STATUS", "COMPLETED");
                SetPercent(100);
                if (component.Find("COMPLETED") is null)
                {
                    Set("COMPLETED", CalendarValues.FormatInstant(context.Now));
                }

                return;
            case TaskProgress.NotStarted:
                if (component.Find("STATUS") is not null)
                {
                    Set("STATUS", "NEEDS-ACTION");
                }

                component.RemoveAll("COMPLETED");
                if (patch.PercentComplete is null)
                {
                    SetPercent(null);
                }

                return;
            default:
                Set("STATUS", patch.TaskProgress == TaskProgress.InProgress ? "IN-PROCESS" : "CANCELLED");
                component.RemoveAll("COMPLETED");
                if (patch.PercentComplete is null && component.Find("PERCENT-COMPLETE")?.Value.Trim() == "100")
                {
                    SetPercent(null);
                }

                return;
        }
    }

    private void SetPercent(int? percent)
    {
        if (percent is null)
        {
            component.RemoveAll("PERCENT-COMPLETE");
        }
        else
        {
            Set("PERCENT-COMPLETE", Math.Clamp(percent.Value, 0, 100).ToString(CultureInfo.InvariantCulture));
        }
    }

    private void ApplyReminders(IReadOnlyList<ReminderDraft>? reminders, EditContext context)
    {
        if (reminders is null)
        {
            return;
        }

        var kept = reminders.Select(reminder => reminder.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (alarm, reminder) in ItemReader.ReadAlarms(component, zones).ToList())
        {
            if (!kept.Contains(reminder.Key))
            {
                component.Remove(alarm);
            }
        }

        foreach (var draft in reminders.Where(reminder => reminder.Key is null))
        {
            var alarm = new ContentComponent("VALARM");
            var title = component.Find("SUMMARY")?.Text is { Length: > 0 } given ? given : "Reminder";
            alarm.Add(ContentLine.Create("ACTION", draft.Action == ReminderAction.Email ? "EMAIL" : "DISPLAY"));
            alarm.Add(ContentLine.CreateText("DESCRIPTION", draft.Action != ReminderAction.Email ? title
                : string.Join('\n', new[] { title, component.Find("LOCATION")?.Text, component.Find("DESCRIPTION")?.Text }.Where(line => !string.IsNullOrWhiteSpace(line)))));
            if (draft.Action == ReminderAction.Email)
            {
                // RFC 5545, 3.6.6: a subject, a text and whom it is for.
                alarm.Add(ContentLine.CreateText("SUMMARY", title));
                foreach (var address in context.UserAddresses.Take(1))
                {
                    alarm.Add(ContentLine.Create("ATTENDEE", $"mailto:{address}"));
                }
            }

            // A task without a start has only its due time to count from.
            var isFromEnd = draft.Anchor == ReminderAnchor.End || component.Find("DTSTART") is null;
            var trigger = CalendarValues.FormatDuration(draft.Offset);
            alarm.Add(draft.At is { } fixedTime
                ? ContentLine.Create("TRIGGER", CalendarValues.FormatInstant(fixedTime), ContentParameter.Create("VALUE", "DATE-TIME"))
                : isFromEnd
                ? ContentLine.Create("TRIGGER", trigger, ContentParameter.Create("RELATED", "END"))
                : ContentLine.Create("TRIGGER", trigger));
            component.Add(alarm);
        }
    }

    private void ApplyAttendees(ItemPatch patch)
    {
        if (patch.Attendees is not { } attendees)
        {
            return;
        }

        var wanted = attendees.DistinctBy(attendee => attendee.Address, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(attendee => attendee.Address, StringComparer.OrdinalIgnoreCase);
        foreach (var line in component.FindAll("ATTENDEE").ToList())
        {
            if (!wanted.Remove(ItemReader.ReadAddress(line.Value), out var attendee))
            {
                component.Remove(line);
                continue;
            }

            var role = FormatRole(attendee.Role);
            var hasRole = (line.Parameter("ROLE")?.ToUpperInvariant() ?? "REQ-PARTICIPANT") == role;
            component.Replace(line, hasRole ? line : line.WithParameter("ROLE", role));
        }

        foreach (var attendee in wanted.Values)
        {
            var parameters = new List<ContentParameter>
            {
                // SOGo books a room only for the role everybody has. As a "non-participant" it accepts and stays free (architecture/02, 5.8).
                ContentParameter.Create("CUTYPE", attendee.Kind switch { AttendeeKind.Room => "ROOM", AttendeeKind.Resource => "RESOURCE", AttendeeKind.Group => "GROUP", _ => "INDIVIDUAL" }),
                ContentParameter.Create("ROLE", FormatRole(attendee.Role)),
                ContentParameter.Create("PARTSTAT", "NEEDS-ACTION"),
                ContentParameter.Create("RSVP", "TRUE")
            };
            if (!string.IsNullOrWhiteSpace(attendee.Name))
            {
                parameters.Insert(0, ContentParameter.Create("CN", attendee.Name));
            }

            component.Add(ContentLine.Create("ATTENDEE", FormatAddress(attendee.Address), parameters));
        }

        if (attendees.Count == 0)
        {
            component.RemoveAll("ORGANIZER");
        }
        else if (component.Find("ORGANIZER") is null)
        {
            var organizer = patch.Organizer ?? throw new ArgumentException("A meeting needs an organiser.", nameof(patch));
            component.Add(string.IsNullOrWhiteSpace(organizer.Name)
                ? ContentLine.Create("ORGANIZER", FormatAddress(organizer.Address))
                : ContentLine.Create("ORGANIZER", FormatAddress(organizer.Address), ContentParameter.Create("CN", organizer.Name)));
        }
    }

    private static string FormatAddress(string address) => address.Contains(':', StringComparison.Ordinal)
        ? address
        : "mailto:" + address.Replace("%", "%25", StringComparison.Ordinal).Replace(" ", "%20", StringComparison.Ordinal);

    private static string FormatRole(AttendeeRole role) => role switch
    {
        AttendeeRole.Optional => "OPT-PARTICIPANT",
        AttendeeRole.Informational => "NON-PARTICIPANT",
        _ => "REQ-PARTICIPANT"
    };
}
