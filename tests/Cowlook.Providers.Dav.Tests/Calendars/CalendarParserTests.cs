using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

public sealed class CalendarParserTests
{
    /// <summary>An invitation as Exchange sends it, shortened. Names are made up.</summary>
    private static readonly string Exchange = Samples.Calendar(
        "METHOD:REQUEST", "BEGIN:VTIMEZONE", "TZID:W. Europe Standard Time", "BEGIN:STANDARD", "DTSTART:16010101T030000",
        "TZOFFSETFROM:+0200", "TZOFFSETTO:+0100", "RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=10", "END:STANDARD", "BEGIN:DAYLIGHT",
        "DTSTART:16010101T020000", "TZOFFSETFROM:+0100", "TZOFFSETTO:+0200", "RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=3",
        "END:DAYLIGHT", "END:VTIMEZONE", "BEGIN:VEVENT", "ORGANIZER;CN=Olga Organizer;SENT-BY=\"MAILTO:secretary@example.com\":mailto:olga@example.com",
        "ATTENDEE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;CN=me@example.org:mailto:me@example.org",
        "ATTENDEE;ROLE=OPT-PARTICIPANT;PARTSTAT=TENTATIVE;CN=\"Doe, Jane\":mailto:jane@example.com",
        "ATTENDEE;CUTYPE=ROOM;ROLE=NON-PARTICIPANT;PARTSTAT=ACCEPTED:mailto:room1@example.com", "ATTENDEE:urn:uuid:1234",
        "DESCRIPTION;LANGUAGE=en-US:Agenda\\n\\n* one\\, two\\n", "UID:040000008200E00074C5B7101A82E008",
        "SUMMARY;LANGUAGE=en-US:Budget", "DTSTART;TZID=W. Europe Standard Time:20270329T100000", "DTEND;TZID=W. Europe Standard Time:20270329T110000",
        "CLASS:CONFIDENTIAL", "PRIORITY:5", "DTSTAMP:20270101T120000Z", "TRANSP:OPAQUE", "STATUS:CONFIRMED", "SEQUENCE:3", "LOCATION;LANGUAGE=en-US:Room 1",
        "X-MICROSOFT-CDO-BUSYSTATUS:OOF", "X-MICROSOFT-SKYPETEAMSMEETINGURL:https://meet.example.com/abc", "CATEGORIES:Red,Blue\\, light",
        "CATEGORIES:Red", "ATTACH;FMTTYPE=application/pdf;X-FILENAME=\"a b.pdf\":https://files.example.com/1", "ATTACH;ENCODING=BASE64;VALUE=BINARY:QUJDRA==",
        "BEGIN:VALARM", "DESCRIPTION:REMINDER", "TRIGGER;RELATED=START:-PT15M", "ACTION:DISPLAY", "END:VALARM",
        "BEGIN:VALARM", "UID:alarm-2", "TRIGGER;VALUE=DATE-TIME:20270328T080000Z", "ACTION:EMAIL", "END:VALARM",
        "BEGIN:VALARM", "TRIGGER;RELATED=END:PT1H", "ACTION:AUDIO", "END:VALARM", "END:VEVENT");

    [Fact]
    public void All_fields_of_an_invitation_are_read()
    {
        var content = Samples.Parse(Exchange);
        Assert.Equal((ParseStatus.Ok, CalendarObjectMarks.None, "REQUEST"), (content.Status, content.Marks, content.Method));
        var item = Assert.Single(content.Events);
        Assert.Equal("040000008200E00074C5B7101A82E008", item.Uid);
        Assert.Equal(("Budget", "Agenda\n\n* one, two\n", "Room 1"), (item.Title, item.Description, item.Location));
        Assert.Equal("2027-03-29T10:00+02:00", Samples.Format(item.Start));
        Assert.Equal(("Europe/Berlin", "W. Europe Standard Time", ZoneSource.WindowsName), (item.Start.Zone!.Id, item.Start.SourceZoneId, item.Start.ZoneSource));
        Assert.Equal((ShowAs.OutOfOffice, Classification.Confidential, EventStatus.Confirmed, 3), (item.ShowAs, item.Classification, item.Status, item.Sequence));
        Assert.Equal(["Red", "Blue, light"], item.Categories);
        Assert.Equal(new Participant("olga@example.com", "Olga Organizer", "secretary@example.com"), item.Organizer);
        Assert.Equal(
        [
            new Attendee("me@example.org", "me@example.org", AttendeeRole.Required, AttendeeKind.Individual, ResponseStatus.NeedsAction, true, null),
            new Attendee("jane@example.com", "Doe, Jane", AttendeeRole.Optional, AttendeeKind.Individual, ResponseStatus.Tentative, false, null),
            new Attendee("room1@example.com", null, AttendeeRole.Informational, AttendeeKind.Room, ResponseStatus.Accepted, false, null),
            new Attendee("urn:uuid:1234", null, AttendeeRole.Required, AttendeeKind.Individual, ResponseStatus.NeedsAction, false, null)
        ], item.Attendees);
        Assert.Equal("https://meet.example.com/abc", item.JoinUrl);
        Assert.Equal([new AttachmentRef("https://files.example.com/1", "application/pdf", "a b.pdf", null), new AttachmentRef(null, null, null, 6, "6a94721a1ca68b4ed1900eee")], item.Attachments);
        Assert.Equal([(ReminderAction.Display, ReminderAnchor.Start, (Duration?)Duration.FromMinutes(-15)), (ReminderAction.Email, ReminderAnchor.Start, null),
            (ReminderAction.Display, ReminderAnchor.End, Duration.FromHours(1))], item.Reminders.Select(r => (r.Action, r.Anchor, r.Offset)));
        Assert.Equal("alarm-2", item.Reminders[1].Key);
        Assert.Equal(Instant.FromUtc(2027, 3, 28, 8, 0), item.Reminders[1].At);
        Assert.Equal(new(ParticipationRole.Attendee, ResponseStatus.NeedsAction, "me@example.org"), MyParticipation.Of(item, ["ME@example.org"]));
        Assert.Equal(ParticipationRole.Organizer, MyParticipation.Of(item, ["olga@example.com"]).Role);
        Assert.Equal(ParticipationRole.None, MyParticipation.Of(item, ["x@example.com"]).Role);
    }

    [Theory]
    [InlineData("DTSTART;VALUE=DATE:20270104", "2027-01-04", "2027-01-05")]
    [InlineData("DTSTART:20270104", "2027-01-04", "2027-01-05")]
    [InlineData("DTSTART;VALUE=DATE:20270104|DTEND;VALUE=DATE:20270107", "2027-01-04", "2027-01-07")]
    [InlineData("DTSTART;VALUE=DATE:20270104|DTEND;VALUE=DATE:20270104", "2027-01-04", "2027-01-05")]
    [InlineData("DTSTART;VALUE=DATE:20270104|DURATION:P3D", "2027-01-04", "2027-01-07")]
    [InlineData("DTSTART:20270104T090000Z|DTEND:20270104T100000Z", "2027-01-04T09:00Z", "2027-01-04T10:00Z")]
    [InlineData("DTSTART:20270104T090000|DTEND:20270104T100000", "2027-01-04T09:00", "2027-01-04T10:00")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270104T090000|DURATION:PT1H30M", "2027-01-04T09:00+01:00", "2027-01-04T10:30+01:00")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270327T090000|DURATION:P1DT1H", "2027-03-27T09:00+01:00", "2027-03-28T10:00+02:00")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270104T090000", "2027-01-04T09:00+01:00", "2027-01-04T09:00+01:00")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270104T090000|DTEND:20270104T100000Z", "2027-01-04T09:00+01:00", "2027-01-04T10:00Z")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270104T090000|DTEND;TZID=Europe/Berlin:20270104T080000", "2027-01-04T09:00+01:00", "2027-01-04T09:00+01:00")]
    [InlineData("DTSTART;TZID=Europe/Berlin:20270104T090000Z", "2027-01-04T09:00Z", "2027-01-04T09:00Z")]
    [InlineData("DTSTART:20270104T235960Z", "2027-01-04T23:59Z", "2027-01-04T23:59Z")]
    public void The_four_kinds_of_time_are_kept_apart(string lines, string start, string end)
    {
        var item = Samples.ReadEvent(Samples.Event(lines.Split('|')));
        Assert.Equal((start, end), (Samples.Format(item.Start), Samples.Format(item.End)));
    }

    [Theory]
    [InlineData("FREQ=DAILY;INTERVAL=2;COUNT=10", RecurrencePatternType.Daily, 2, "", null, null, null, null, 10)]
    [InlineData("FREQ=WEEKLY", RecurrencePatternType.Weekly, 1, "Monday", null, null, null, null, null)]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=WE,MO;WKST=SU;UNTIL=20270630T215959Z", RecurrencePatternType.Weekly, 2, "Monday Wednesday", null, null, null, "2027-06-30", null)]
    [InlineData("FREQ=WEEKLY;UNTIL=20270630T060000Z", RecurrencePatternType.Weekly, 1, "Monday", null, null, null, "2027-06-29", null)]
    [InlineData("FREQ=MONTHLY", RecurrencePatternType.MonthlyOnDay, 1, "", 4, null, null, null, null)]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=15", RecurrencePatternType.MonthlyOnDay, 1, "", 15, null, null, null, null)]
    [InlineData("FREQ=MONTHLY;BYDAY=FR;BYSETPOS=-1", RecurrencePatternType.MonthlyOnWeekday, 1, "Friday", null, null, WeekPosition.Last, null, null)]
    [InlineData("FREQ=MONTHLY;BYDAY=2TU", RecurrencePatternType.MonthlyOnWeekday, 1, "Tuesday", null, null, WeekPosition.Second, null, null)]
    [InlineData("FREQ=YEARLY", RecurrencePatternType.YearlyOnDate, 1, "", 4, 1, null, null, null)]
    [InlineData("FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=26", RecurrencePatternType.YearlyOnDate, 1, "", 26, 12, null, null, null)]
    [InlineData("FREQ=YEARLY;BYMONTH=11;BYDAY=TH;BYSETPOS=4", RecurrencePatternType.YearlyOnWeekday, 1, "Thursday", null, 11, WeekPosition.Fourth, null, null)]
    public void The_six_patterns_are_recognised(string rule, RecurrencePatternType type, int interval, string days, int? dayOfMonth, int? month,
        WeekPosition? position, string? until, int? count)
    {
        var recurrence = Samples.ReadEvent(Samples.Event("DTSTART;TZID=Europe/Berlin:20270104T090000", "RRULE:" + rule)).Recurrence!;
        var pattern = recurrence.Pattern!;
        Assert.Equal((type, interval, dayOfMonth, month, position), (pattern.Type, pattern.Interval, pattern.DayOfMonth, pattern.Month, pattern.Position));
        Assert.Equal(days, string.Join(' ', pattern.DaysOfWeek));
        Assert.Equal((until, count), (recurrence.Range!.Until?.ToString("uuuu-MM-dd", null), recurrence.Range.Count));
        Assert.Equal([rule], recurrence.RuleTexts);
    }

    [Theory]
    [InlineData("FREQ=MONTHLY;BYDAY=5FR")]
    [InlineData("FREQ=MONTHLY;BYDAY=MO,TU;BYSETPOS=1")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1,15")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1")]
    [InlineData("FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13")]
    [InlineData("FREQ=DAILY;BYDAY=MO,TU")]
    [InlineData("FREQ=DAILY;INTERVAL=1000")]
    [InlineData("FREQ=DAILY;COUNT=1000")]
    [InlineData("FREQ=DAILY;BYHOUR=9,10")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=20")]
    [InlineData("FREQ=YEARLY;BYMONTH=1,2;BYMONTHDAY=1")]
    public void Other_rules_are_kept_as_text(string rule)
    {
        var recurrence = Samples.ReadEvent(Samples.Event("DTSTART;TZID=Europe/Berlin:20270104T090000", "RRULE:" + rule)).Recurrence!;
        Assert.Null(recurrence.Pattern);
        Assert.False(recurrence.HasUnsupportedParts);
        Assert.Equal([rule], recurrence.RuleTexts);
    }

    [Fact]
    public void Exceptions_and_excluded_dates_match_in_any_form()
    {
        // The exception is named in UTC, one excluded date in another zone, and one as a date.
        var content = Samples.Parse(Samples.Calendar(
            "BEGIN:VEVENT", "UID:1", "RECURRENCE-ID:20270105T080000Z", "DTSTART;TZID=Europe/Berlin:20270105T140000", "DURATION:PT1H", "SUMMARY:Moved", "END:VEVENT",
            "BEGIN:VEVENT", "UID:1", "DTSTART;TZID=Europe/Berlin:20270104T090000", "DURATION:PT1H", "SUMMARY:Daily", "RRULE:FREQ=DAILY;COUNT=6",
            "EXDATE;TZID=America/New_York:20270106T030000", "EXDATE;VALUE=DATE:20270107", "END:VEVENT",
            "BEGIN:VEVENT", "UID:1", "RECURRENCE-ID;TZID=Europe/Berlin:20270108T090000", "DTSTART;TZID=Europe/Berlin:20270108T090000", "SUMMARY:Daily", "STATUS:CANCELLED", "END:VEVENT"));
        var occurrences = Samples.Occurrences.Build(content, Samples.Window(2027, 2028), ExpansionLimits.Default).Items;
        Assert.Equal(["20270104T080000Z 2027-01-04T09:00+01:00 Daily", "20270105T080000Z 2027-01-05T14:00+01:00 Moved",
            "20270108T080000Z 2027-01-08T09:00+01:00 Daily", "20270109T080000Z 2027-01-09T09:00+01:00 Daily"],
            occurrences.Select(item => $"{item.Key} {Samples.Format(item.Start)} {item.Item.Title}"));
        Assert.Equal([false, true, true, false], occurrences.Select(item => item.IsException));
        Assert.Equal(EventStatus.Cancelled, ((CalendarEvent)occurrences[2].Item).Status);
    }

    [Fact]
    public void Exceptions_without_their_series_are_shown()
    {
        var content = Samples.Parse(Samples.Calendar("BEGIN:VEVENT", "UID:1", "RECURRENCE-ID:20270105T080000Z", "DTSTART:20270105T090000Z", "END:VEVENT"));
        Assert.Equal(CalendarObjectMarks.OrphanExceptions, content.Marks);
        Assert.Null(content.Main);
        Assert.Equal("20270105T080000Z", Assert.Single(Samples.Occurrences.Build(content, Samples.Window(2027, 2028), ExpansionLimits.Default).Items).Key);
    }

    [Fact]
    public void Peculiar_objects_are_marked()
    {
        Assert.Equal(CalendarObjectMarks.HasSeveralRules, Samples.Parse(Samples.Event("DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY", "RRULE:FREQ=WEEKLY")).Marks);
        Assert.Equal(CalendarObjectMarks.HasSeveralRules, Samples.Parse(Samples.Event("DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY", "EXRULE:FREQ=WEEKLY")).Marks);
        Assert.Equal(CalendarObjectMarks.HasThisAndFuture | CalendarObjectMarks.OrphanExceptions,
            Samples.Parse(Samples.Event("RECURRENCE-ID;RANGE=THISANDFUTURE:20270104T090000Z", "DTSTART:20270104T090000Z")).Marks);
        Assert.Equal(CalendarObjectMarks.HasSeveralUids, Samples.Parse(Samples.Calendar(
            "BEGIN:VEVENT", "UID:1", "DTSTART:20270104T090000Z", "END:VEVENT", "BEGIN:VEVENT", "UID:2", "DTSTART:20270104T090000Z", "END:VEVENT")).Marks);
    }

    [Theory]
    [InlineData("SUMMARY:No start")]
    [InlineData("DTSTART:yesterday")]
    [InlineData("DTSTART:20271332T090000Z")]
    [InlineData("DTSTART:00000000T000000Z")]
    [InlineData("DTSTART:20270104T090000Z|RECURRENCE-ID:never")]
    public void An_event_without_a_usable_start_is_left_out(string lines)
    {
        var content = Samples.Parse(Samples.Event(lines.Split('|')));
        Assert.Equal(ParseStatus.Partial, content.Status);
        Assert.Empty(content.Items);
    }

    [Fact]
    public void Hostile_values_do_no_harm()
    {
        var item = Samples.ReadEvent(Samples.Event("DTSTART:20270104T090000Z", "DURATION:P99999999999D", "SEQUENCE:99999999999999999999",
            "ATTENDEE:", "ATTENDEE;CN=:mailto:", "CATEGORIES:,,,", "RRULE:FREQ=DAILY;UNTIL=99991231T235959Z", "ATTACH:javascript:alert(1)", "URL:javascript:alert(1)",
            "BEGIN:VALARM", "TRIGGER:-P9999999999999W", "ACTION:DISPLAY", "END:VALARM"));
        Assert.Equal(item.Start, item.End);
        Assert.Null(item.JoinUrl);
        Assert.Empty(item.Reminders);
        Assert.Empty(item.Categories);
    }

    [Fact]
    public void Tasks_are_read()
    {
        var content = Samples.Parse(Samples.Calendar("BEGIN:VTODO", "UID:t1", "SUMMARY:Tax return", "DESCRIPTION:Notes\\nhere", "DTSTART;VALUE=DATE:20270104",
            "DUE;VALUE=DATE:20270131", "PRIORITY:1", "PERCENT-COMPLETE:40", "STATUS:IN-PROCESS", "CATEGORIES:Home", "RRULE:FREQ=YEARLY",
            "BEGIN:VALARM", "TRIGGER;RELATED=END:-P1D", "ACTION:DISPLAY", "END:VALARM", "END:VTODO"));
        var task = Assert.Single(content.Tasks);
        Assert.Equal(("Tax return", "Notes\nhere", 1, 40, TaskProgress.InProgress), (task.Title, task.Description, task.Priority, task.PercentComplete, task.Status));
        Assert.Equal(("2027-01-04", "2027-01-31"), (Samples.Format(task.Start!), Samples.Format(task.Due!)));
        Assert.Equal(RecurrencePatternType.YearlyOnDate, task.Recurrence!.Pattern!.Type);
        Assert.Equal((ReminderAnchor.End, Duration.FromDays(-1)), (task.Reminders[0].Anchor, task.Reminders[0].Offset));
        Assert.Equal(["2027-01-04", "2028-01-04"], Samples.Occurrences.Build(content, Samples.Window(2027, 2029), ExpansionLimits.Default)
            .Items.Select(item => Samples.Format(item.Start)));
    }

    [Theory]
    [InlineData("", TaskProgress.NotStarted)]
    [InlineData("PERCENT-COMPLETE:50", TaskProgress.InProgress)]
    [InlineData("PERCENT-COMPLETE:100", TaskProgress.Completed)]
    [InlineData("COMPLETED:20270104T100000Z", TaskProgress.Completed)]
    [InlineData("STATUS:CANCELLED", TaskProgress.Cancelled)]
    [InlineData("STATUS:NEEDS-ACTION|PERCENT-COMPLETE:30", TaskProgress.NotStarted)]
    public void The_state_of_a_task_comes_from_what_is_there(string lines, TaskProgress expected)
    {
        var task = Samples.Parse(Samples.Calendar(["BEGIN:VTODO", "UID:t1", .. lines.Split('|', StringSplitOptions.RemoveEmptyEntries), "END:VTODO"])).Tasks.Single();
        Assert.Equal(expected, task.Status);
        Assert.Null(task.AnchorStart);
    }

    [Fact]
    public void A_recurring_task_without_a_start_recurs_by_its_due_time()
    {
        var content = Samples.Parse(Samples.Calendar("BEGIN:VTODO", "UID:t1", "DUE;TZID=Europe/Berlin:20270104T170000", "RRULE:FREQ=WEEKLY;COUNT=2", "END:VTODO"));
        var occurrences = Samples.Occurrences.Build(content, Samples.Window(2027, 2028), ExpansionLimits.Default).Items;
        Assert.Equal(["2027-01-04T17:00+01:00", "2027-01-11T17:00+01:00"], occurrences.Select(item => Samples.Format(item.End)));
    }

    [Theory]
    [InlineData("DTSTART:20270104T090000Z|DTEND:20270104T100000Z", "2027-01-04T10:00:00Z")]
    [InlineData("DTSTART:20270104T090000Z|DTEND:20270104T100000Z|RRULE:FREQ=DAILY;COUNT=3", "2027-01-06T10:00:00Z")]
    [InlineData("DTSTART:20270104T090000Z|DTEND:20270104T100000Z|RRULE:FREQ=DAILY", null)]
    [InlineData("DTSTART:20270104T090000Z|DTEND:20270104T100000Z|RDATE:20270901T090000Z", "2027-09-01T10:00:00Z")]
    public void The_extent_of_an_object_is_known(string lines, string? expected)
    {
        var extent = Samples.Occurrences.FindExtent(Samples.Parse(Samples.Event(lines.Split('|'))), ExpansionLimits.Default);
        Assert.Equal("2027-01-04T09:00Z", Samples.Format(extent.FirstStart!));
        Assert.Equal(expected, extent.End?.ToString());
    }
}
