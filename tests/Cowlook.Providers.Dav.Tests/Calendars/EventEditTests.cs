using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

/// <summary>Every edit changes exactly the expected lines of an object that another program wrote.</summary>
public sealed class EventEditTests
{
    private const string Berlin = "Europe/Berlin";

    /// <summary>A series with an exception, an excluded date, an odd zone name and things nobody else understands.</summary>
    private static readonly string Series = Samples.Calendar(
        "X-WR-CALNAME:Foreign", "BEGIN:VTIMEZONE", "TZID:W. Europe Standard Time", "BEGIN:STANDARD", "DTSTART:16010101T030000",
        "TZOFFSETFROM:+0200", "TZOFFSETTO:+0100", "RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=10", "END:STANDARD", "BEGIN:DAYLIGHT",
        "DTSTART:16010101T020000", "TZOFFSETFROM:+0100", "TZOFFSETTO:+0200", "RRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=3",
        "END:DAYLIGHT", "END:VTIMEZONE", "BEGIN:VEVENT", "UID:series", "DTSTAMP:20260101T000000Z", "X-FIRST;X-P=\"1;2\":a,b;c",
        "DTSTART;TZID=W. Europe Standard Time:20270322T090000", "DTEND;TZID=W. Europe Standard Time:20270322T100000",
        "RRULE:FREQ=WEEKLY;BYDAY=MO;UNTIL=20270531T070000Z", "EXDATE;TZID=W. Europe Standard Time:20270412T090000",
        "SUMMARY;LANGUAGE=de:Team", "LOCATION:Raum 1", "DESCRIPTION:Alt", "X-ALT-DESC;FMTTYPE=text/html:<b>Alt</b>", "CATEGORIES:A,B",
        "BEGIN:VALARM", "ACTION:DISPLAY", "TRIGGER:-PT15M", "X-SOUND:ping", "END:VALARM", "END:VEVENT",
        "BEGIN:VEVENT", "UID:series", "DTSTAMP:20260101T000000Z", "RECURRENCE-ID;TZID=W. Europe Standard Time:20270329T090000",
        "DTSTART;TZID=W. Europe Standard Time:20270329T110000", "DTEND;TZID=W. Europe Standard Time:20270329T120000", "SUMMARY:Team, later", "END:VEVENT");

    [Fact]
    public void A_reminder_by_mail_says_whom_it_is_for_and_what_it_is_about()
    {
        var changed = Samples.Editor.UpdateEvent(Series, new() { Reminders = [new(null, Duration.FromHours(-1), Action: ReminderAction.Email)] }, ExceptionHandling.Fail, Samples.Context);
        var alarm = changed[changed.IndexOf("BEGIN:VALARM", StringComparison.Ordinal)..changed.IndexOf("END:VALARM", StringComparison.Ordinal)].ReplaceLineEndings("\n").Split('\n');
        Assert.Equal(["ACTION:EMAIL", $"ATTENDEE:mailto:{Samples.Context.UserAddresses.First()}", "DESCRIPTION:Team\\nRaum 1\\nAlt", "SUMMARY:Team", "TRIGGER:-PT1H"], alarm.Where(line => line.Contains(':', StringComparison.Ordinal)).Skip(1).Order(StringComparer.Ordinal));
        Assert.Equal((ReminderAction.Email, Duration.FromHours(-1)), Samples.Parser.Parse(changed, ParseLimits.Stored).Events.First().Reminders.Single() is var reminder ? (reminder.Action, reminder.Offset) : default);
    }

    [Fact]
    public void Text_fields_change_their_own_lines()
    {
        AssertUpdate(new() { Title = "Neu, besser" }, "-SUMMARY;LANGUAGE=de:Team", "+SUMMARY;LANGUAGE=de:Neu\\, besser");
        AssertUpdate(new() { Location = new(null) }, "-LOCATION:Raum 1");
        AssertUpdate(new() { Description = "Zeile 1\nZeile 2" }, "-DESCRIPTION:Alt", "-X-ALT-DESC;FMTTYPE=text/html:<b>Alt</b>", "+DESCRIPTION:Zeile 1\\nZeile 2");
        AssertUpdate(new() { Classification = Classification.Private, Categories = ["A", "C, D"] },
            "-CATEGORIES:A,B", "+CLASS:PRIVATE", "+CATEGORIES:A,C\\, D");
        AssertUpdate(new() { ShowAs = ShowAs.Free, Status = EventStatus.Tentative }, "+STATUS:TENTATIVE", "+TRANSP:TRANSPARENT");
        AssertUpdate(new() { ShowAs = ShowAs.OutOfOffice }, "+TRANSP:OPAQUE", "+X-MICROSOFT-CDO-BUSYSTATUS:OOF");
    }

    [Fact]
    public void Links_and_the_place_to_meet_online_have_lines_of_their_own()
    {
        const string file = "ATTACH;FMTTYPE=text/plain;ENCODING=BASE64;VALUE=BINARY;FILENAME=notes.txt:SGVsbG8=";
        var raw = Series.Replace("LOCATION:Raum 1", $"LOCATION:Raum 1\r\nATTACH:https://example.org/old\r\nATTACH:https://example.org/kept\r\n{file}\r\nX-GOOGLE-CONFERENCE:https://meet.example/abc", StringComparison.Ordinal);
        var item = Samples.ReadEvent(raw);
        Assert.Equal("https://meet.example/abc", item.JoinUrl);
        var changed = Samples.Editor.UpdateEvent(raw, new() { JoinUrl = "https://meet.example.org/x", Links = [new("https://example.org/kept", null), new("https://example.org/new?a=1,2", "The plan")] }, ExceptionHandling.Fail, Samples.Context);
        var after = Samples.ReadEvent(changed);
        Assert.Equal("https://meet.example.org/x", after.JoinUrl);
        Assert.Equal([("https://example.org/kept", null), (null, "notes.txt"), ("https://example.org/new?a=1,2", "The plan")], after.Attachments.Select(attachment => (attachment.Uri, attachment.FileName)));
        Assert.DoesNotContain("X-GOOGLE-CONFERENCE", changed, StringComparison.Ordinal);
        Assert.Contains(file, changed, StringComparison.Ordinal);

        var inside = Samples.Parser.ReadAttachment(changed, after.Attachments[1].InlineId!)!;
        Assert.Equal(("notes.txt", "Hello"), (inside.Name, System.Text.Encoding.UTF8.GetString(inside.Content)));
        Assert.Null(Samples.Parser.ReadAttachment(changed, "somethingelse"));
        Assert.Null(Samples.ReadEvent(Samples.Editor.UpdateEvent(changed, new() { JoinUrl = new(null), Links = [] }, ExceptionHandling.Fail, Samples.Context)).JoinUrl);
    }

    [Fact]
    public void A_copy_for_others_says_nothing_about_people()
    {
        var raw = Series.Replace("LOCATION:Raum 1", "LOCATION:Raum 1\r\nORGANIZER:mailto:boss@example.org\r\nATTENDEE:mailto:me@example.org\r\nCLASS:PRIVATE\r\nX-MOZ-GENERATION:3\r\nCONFERENCE:https://meet.example/abc", StringComparison.Ordinal);
        var all = Samples.Editor.CreateCopy(raw, null, Samples.Context);
        foreach (var hidden in new[] { "boss@", "me@example", "CLASS", "CATEGORIES", "VALARM", "X-MOZ", "X-WR-CALNAME" })
        {
            Assert.DoesNotContain(hidden, all, StringComparison.Ordinal);
        }

        Assert.Equal(2, Samples.Parser.Parse(all, ParseLimits.Stored).Events.Count());
        Assert.Contains("RRULE:", all, StringComparison.Ordinal);
        var item = Samples.ReadEvent(all);
        Assert.Equal(("Team", "Raum 1", "https://meet.example/abc"), (item.Title, item.Location, item.JoinUrl));

        var one = Samples.Editor.CreateCopy(raw, OccurrenceKey.Format(EventTime.Zoned(new(2027, 4, 5, 9, 0), DateTimeZoneProviders.Tzdb[Berlin])), Samples.Context);
        var single = Assert.Single(Samples.Parser.Parse(one, ParseLimits.Stored).Events);
        Assert.Equal((new LocalDateTime(2027, 4, 5, 9, 0), null, null), (single.Start.Nominal, single.Recurrence, single.RecurrenceId));
        Assert.DoesNotContain("RECURRENCE-ID", one, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CopyDetail.Titles, "SUMMARY;LANGUAGE=de:Team")]
    [InlineData(CopyDetail.Busy, "SUMMARY:Belegt")]
    public void A_copy_with_less_detail_has_only_times_and_a_title(CopyDetail detail, string title)
    {
        var copy = Samples.Editor.CreateCopy(Series, null, Samples.Context, detail, "Belegt", "abc");
        Assert.Contains(title, copy, StringComparison.Ordinal);
        Assert.Equal(2, copy.Split("UID:abc").Length - 1);
        foreach (var hidden in new[] { "LOCATION", "DESCRIPTION", "X-", "CATEGORIES", "UID:series" })
        {
            Assert.DoesNotContain(hidden, copy, StringComparison.Ordinal);
        }

        var content = Samples.Parser.Parse(copy, ParseLimits.Stored);
        Assert.Equal((2, 1), (content.Events.Count(), content.Events.First().Recurrence!.ExcludedDates.Count));
        Assert.Equal(detail == CopyDetail.Busy ? "Belegt" : "Team, later", content.Events.Last().Title);
    }

    [Fact]
    public void An_edit_without_a_difference_returns_the_same_text()
    {
        var item = Samples.ReadEvent(Series);
        Assert.Same(Series, Update(new()
        {
            Title = "Team",
            Times = (item.Start, item.End),
            Location = "Raum 1",
            Description = "Alt",
            ShowAs = ShowAs.Busy,
            Classification = Classification.Normal,
            Status = EventStatus.Confirmed,
            Categories = ["A", "B"],
            Reminders = [new(item.Reminders[0].Key, Duration.Zero)],
            Recurrence = new(new(item.Recurrence!.Pattern!, item.Recurrence.Range!)),
            Attendees = []
        }));
        Assert.Same(Series, Samples.Editor.UpdateEventOccurrence(Series, "20270405T070000Z", new() { Title = "Team" }, Samples.Context));
    }

    [Fact]
    public void An_edit_stamps_the_changed_component_only()
    {
        var edited = Update(new() { Title = "x" });
        Assert.Equal(1, Count(edited, "DTSTAMP:20270102T030405Z"));
        Assert.Equal(1, Count(edited, "LAST-MODIFIED:20270102T030405Z"));
        Assert.Equal(1, Count(edited, "DTSTAMP:20260101T000000Z"));
    }

    [Fact]
    public void A_kept_reminder_stays_as_it_is()
    {
        var key = Samples.ReadEvent(Series).Reminders[0].Key;
        AssertUpdate(new() { Reminders = [new(key, Duration.Zero), new(null, Duration.FromMinutes(-90)), new(null, Duration.Zero, ReminderAnchor.End)] },
            "+BEGIN:VALARM", "+ACTION:DISPLAY", "+DESCRIPTION:Team", "+TRIGGER:-PT1H30M", "+END:VALARM",
            "+BEGIN:VALARM", "+ACTION:DISPLAY", "+DESCRIPTION:Team", "+TRIGGER;RELATED=END:PT0S", "+END:VALARM");
        AssertUpdate(new() { Reminders = [] }, "-BEGIN:VALARM", "-ACTION:DISPLAY", "-TRIGGER:-PT15M", "-X-SOUND:ping", "-END:VALARM");
    }

    [Fact]
    public void A_new_time_of_a_series_needs_a_decision_about_its_exceptions()
    {
        var patch = new EventPatch { Times = (Samples.In(Berlin, "2027-03-22T10:30"), Samples.In(Berlin, "2027-03-22T11:30")) };
        var refusal = Assert.Throws<CalendarEditException>(() => Samples.Editor.UpdateEvent(Series, patch, ExceptionHandling.Fail, Samples.Context));
        Assert.Equal((CalendarEditProblem.ExceptionsAffected, 2), (refusal.Problem, refusal.AffectedCount));

        var shifted = Samples.Editor.UpdateEvent(Series, patch, ExceptionHandling.Shift, Samples.Context);
        Assert.Equal(["2027-03-22T10:30+01:00", "2027-03-29T12:30+02:00", "2027-04-05T10:30+02:00", "2027-04-19T10:30+02:00"], Starts(shifted).Take(4));
        Assert.Equal(["2027-05-31T10:30+02:00"], Starts(shifted).TakeLast(1));
        Assert.Contains("BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin\r\n", shifted, StringComparison.Ordinal);
        Assert.Contains("X-FIRST;X-P=\"1;2\":a,b;c\r\n", shifted, StringComparison.Ordinal);

        var dropped = Samples.Editor.UpdateEvent(Series, patch, ExceptionHandling.Drop, Samples.Context);
        Assert.Equal(["2027-03-22T10:30+01:00", "2027-03-29T10:30+02:00", "2027-04-05T10:30+02:00", "2027-04-12T10:30+02:00"], Starts(dropped).Take(4));
        Assert.DoesNotContain("EXDATE", dropped, StringComparison.Ordinal);
        Assert.Equal(1, Count(dropped, "BEGIN:VEVENT"));
    }

    [Fact]
    public void A_series_is_repeated_only_if_a_write_changed_it_together_with_its_exceptions()
    {
        var plain = Samples.Event("DTSTART;TZID=Europe/Berlin:20270104T090000", "DURATION:PT1H", "RRULE:FREQ=DAILY;COUNT=5", "ORGANIZER:mailto:ME@example.org", "ATTENDEE:mailto:anna@example.org");
        var one = Samples.Editor.UpdateEventOccurrence(plain, "20270105T080000Z", new() { Title = "Other" }, Samples.Context);
        var later = new EventPatch { Times = (Samples.In(Berlin, "2027-01-04T10:00"), Samples.In(Berlin, "2027-01-04T11:00")) };
        var both = Samples.Editor.UpdateEvent(one, later, ExceptionHandling.Shift, Samples.Context);
        Assert.Null(Samples.Editor.RepeatSeries(plain, one, Samples.Context));
        Assert.Null(Samples.Editor.RepeatSeries(plain, Samples.Editor.UpdateEvent(plain, later, ExceptionHandling.Fail, Samples.Context), Samples.Context));

        // The second write differs in a single line of the series, and the next one takes it away again.
        var again = Samples.Editor.RepeatSeries(one, both, Samples.Context)!;
        Assert.Equal(["PRIORITY:0"], again.Split("\r\n").Except(both.Split("\r\n")));
        Assert.Equal(both, Samples.Editor.RepeatSeries(one, again, Samples.Context));
        Assert.NotNull(Samples.Editor.RepeatSeries(one, Samples.Editor.UpdateEvent(one, later, ExceptionHandling.Drop, Samples.Context), Samples.Context));

        // Neither the copy of an attendee nor a priority somebody has set is touched.
        Assert.Null(Samples.Editor.RepeatSeries(one, both, Samples.Context with { UserAddresses = ["anna@example.org"] }));
        Assert.Null(Samples.Editor.RepeatSeries(one, both.Replace("RRULE:", "PRIORITY:5\r\nRRULE:", StringComparison.Ordinal), Samples.Context));
    }

    [Fact]
    public void Occurrences_move_along_only_with_the_time_of_day()
    {
        var nextDay = new EventPatch
        {
            Times = (Samples.In(Berlin, "2027-03-23T09:00"), Samples.In(Berlin, "2027-03-23T10:00")),
            Recurrence = new(new(new(RecurrencePatternType.Weekly, 1) { DaysOfWeek = [IsoDayOfWeek.Tuesday] }, RecurrenceRange.Never))
        };
        AssertProblem(CalendarEditProblem.ShiftNotPossible, () => Samples.Editor.UpdateEvent(Series, nextDay, ExceptionHandling.Shift, Samples.Context));
        var otherZone = new EventPatch { Times = (Samples.In("Europe/London", "2027-03-22T09:00"), Samples.In("Europe/London", "2027-03-22T10:00")) };
        AssertProblem(CalendarEditProblem.ShiftNotPossible, () => Samples.Editor.UpdateEvent(Series, otherZone, ExceptionHandling.Shift, Samples.Context));
        var moved = Samples.Editor.UpdateEvent(Series, nextDay, ExceptionHandling.Drop, Samples.Context);
        Assert.Contains("RRULE:FREQ=WEEKLY;BYDAY=TU;WKST=MO\r\n", moved, StringComparison.Ordinal);
    }

    [Fact]
    public void The_start_has_to_be_part_of_the_pattern()
    {
        var patch = new EventPatch { Times = (Samples.In(Berlin, "2027-03-23T09:00"), Samples.In(Berlin, "2027-03-23T10:00")) };
        AssertProblem(CalendarEditProblem.StartOutsidePattern, () => Samples.Editor.UpdateEvent(Series, patch, ExceptionHandling.Drop, Samples.Context));
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(new() { Times = (patch.Times.Value.End, patch.Times.Value.Start) }));
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(new() { Times = (Samples.Day(2027, 3, 22), Samples.Day(2027, 3, 22)) }));
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(new() { Times = (Samples.Day(2027, 3, 22), patch.Times.Value.End) }));
    }

    [Fact]
    public void A_new_length_or_a_new_end_of_the_series_does_not_disturb_the_exceptions()
    {
        AssertUpdate(new() { Times = (Samples.ReadEvent(Series).Start, Samples.In(Berlin, "2027-03-22T09:45")) },
            [.. ZoneLines(Series, Update(new() { Times = (Samples.ReadEvent(Series).Start, Samples.In(Berlin, "2027-03-22T09:45")) })),
                "-DTEND;TZID=W. Europe Standard Time:20270322T100000", "+DTEND;TZID=Europe/Berlin:20270322T094500"]);
        var pattern = Samples.ReadEvent(Series).Recurrence!.Pattern!;
        AssertUpdate(new() { Recurrence = new(new(pattern, new(null, 5))) },
            "-RRULE:FREQ=WEEKLY;BYDAY=MO;UNTIL=20270531T070000Z", "+RRULE:FREQ=WEEKLY;BYDAY=MO;WKST=MO;COUNT=5");

        // The new end is before the excluded date, but after the exception.
        var shorter = new EventPatch { Recurrence = new(new(pattern, new(new(2027, 4, 5), null))) };
        Assert.Equal(1, Assert.Throws<CalendarEditException>(() => Update(shorter)).AffectedCount);
        var result = Samples.Editor.UpdateEvent(Series, shorter, ExceptionHandling.Drop, Samples.Context);
        Assert.Equal(["2027-03-22T09:00+01:00", "2027-03-29T11:00+02:00", "2027-04-05T09:00+02:00"], Starts(result));
        Assert.Contains("UNTIL=20270405T215959Z", result, StringComparison.Ordinal);
    }

    [Fact]
    public void A_series_becomes_its_first_event()
    {
        var single = Samples.Editor.UpdateEvent(Series, new() { Recurrence = new(null) }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["2027-03-22T09:00+01:00"], Starts(single));
        Assert.DoesNotContain("RECURRENCE-ID", single, StringComparison.Ordinal);
        Assert.DoesNotContain("EXDATE", single, StringComparison.Ordinal);
    }

    [Fact]
    public void One_occurrence_becomes_an_exception()
    {
        var edited = Samples.Editor.UpdateEventOccurrence(Series, "20270405T070000Z",
            new() { Title = "Nur heute" }, Samples.Context);
        Assert.Equal(["+BEGIN:VEVENT", "+UID:series", "+X-FIRST;X-P=\"1;2\":a,b;c", "+RECURRENCE-ID;TZID=W. Europe Standard Time:20270405T090000",
            "+DTSTART;TZID=W. Europe Standard Time:20270405T090000", "+DTEND;TZID=W. Europe Standard Time:20270405T100000",
            "+SUMMARY;LANGUAGE=de:Nur heute", "+LOCATION:Raum 1", "+DESCRIPTION:Alt", "+X-ALT-DESC;FMTTYPE=text/html:<b>Alt</b>", "+CATEGORIES:A,B",
            "+BEGIN:VALARM", "+ACTION:DISPLAY", "+TRIGGER:-PT15M", "+X-SOUND:ping", "+END:VALARM", "+END:VEVENT"],
            TextDifference.Between(Series, edited));

        // The second change finds the exception. The key stays, although the time moves.
        var moved = Samples.Editor.UpdateEventOccurrence(edited, "20270405T070000Z",
            new() { Times = (Samples.In(Berlin, "2027-04-06T15:00"), Samples.In(Berlin, "2027-04-06T16:00")) }, Samples.Context);
        var occurrence = Build(moved).Single(item => item.Key == "20270405T070000Z");
        Assert.Equal(("2027-04-06T15:00+02:00", "Nur heute"), (Samples.Format(occurrence.Start), occurrence.Item.Title));
        Assert.Equal(3, Count(moved, "BEGIN:VEVENT"));
    }

    [Theory]
    [InlineData("20270412T070000Z")] // Excluded.
    [InlineData("20270406T070000Z")]
    [InlineData("20270607T070000Z")] // After the end.
    [InlineData("20270405")]
    [InlineData("nonsense")]
    public void An_unknown_occurrence_is_refused(string key)
    {
        AssertProblem(CalendarEditProblem.OccurrenceNotFound, () => Samples.Editor.UpdateEventOccurrence(Series, key, new() { Title = "x" }, Samples.Context));
        AssertProblem(CalendarEditProblem.OccurrenceNotFound, () => Samples.Editor.DeleteOccurrence(Series, key, Samples.Context));
        AssertProblem(CalendarEditProblem.OccurrenceNotFound, () => Samples.Editor.TruncateSeries(Series, key, Samples.Context));
    }

    [Fact]
    public void Deleting_an_occurrence_excludes_it()
    {
        Assert.Equal(["+EXDATE;TZID=W. Europe Standard Time:20270405T090000"],
            TextDifference.Between(Series, Samples.Editor.DeleteOccurrence(Series, "20270405T070000Z", Samples.Context)!));
        var withoutException = Samples.Editor.DeleteOccurrence(Series, "20270329T070000Z", Samples.Context)!;
        Assert.Equal(["2027-03-22T09:00+01:00", "2027-04-05T09:00+02:00"], Starts(withoutException).Take(2));
        Assert.Equal(1, Count(withoutException, "BEGIN:VEVENT"));
    }

    [Fact]
    public void Nothing_is_left_after_the_last_occurrence()
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY;COUNT=2");
        text = Samples.Editor.DeleteOccurrence(text, "20270104T090000Z", Samples.Context)!;
        Assert.Equal(["2027-01-05T09:00Z"], Starts(text));
        Assert.Null(Samples.Editor.DeleteOccurrence(text, "20270105T090000Z", Samples.Context));
        Assert.Null(Samples.Editor.TruncateSeries(Series, "20270322T080000Z", Samples.Context));
        var orphan = Samples.Event("RECURRENCE-ID:20270104T090000Z", "DTSTART:20270104T100000Z");
        Assert.Null(Samples.Editor.DeleteOccurrence(orphan, "20270104T090000Z", Samples.Context));
    }

    [Theory]
    [InlineData("DTSTART;VALUE=DATE:20270104|DTEND;VALUE=DATE:20270105|RRULE:FREQ=DAILY", "20270107", "RRULE:FREQ=DAILY;UNTIL=20270106", 3)]
    [InlineData("DTSTART:20270104T090000|RRULE:FREQ=DAILY", "20270107T090000", "RRULE:FREQ=DAILY;UNTIL=20270107T085959", 3)]
    [InlineData("DTSTART:20270104T090000Z|RRULE:FREQ=DAILY;X-A=1", "20270107T090000Z", null, 0)]
    [InlineData("DTSTART:20270104T090000Z|RRULE:INTERVAL=1;FREQ=DAILY;UNTIL=20270201T000000Z;WKST=SU", "20270107T090000Z", "RRULE:INTERVAL=1;FREQ=DAILY;UNTIL=20270107T085959Z;WKST=SU", 3)]
    [InlineData("DTSTART:20270104T090000Z|RRULE:FREQ=DAILY;COUNT=10|EXDATE:20270105T090000Z,20270108T090000Z", "20270107T090000Z", "RRULE:FREQ=DAILY;COUNT=3", 2)]
    public void A_series_can_end_before_an_occurrence(string lines, string key, string? rule, int count)
    {
        var text = Samples.Event(lines.Split('|'));
        if (rule is null)
        {
            // A rule with unknown parts is not changed. The key cannot be found either.
            Assert.Throws<CalendarEditException>(() => Samples.Editor.TruncateSeries(text, key, Samples.Context));
            return;
        }

        var edited = Samples.Editor.TruncateSeries(text, key, Samples.Context)!;
        Assert.Contains(rule + "\r\n", edited, StringComparison.Ordinal);
        Assert.Equal(count, Starts(edited).Count);
        Assert.DoesNotContain("20270108", edited, StringComparison.Ordinal);
    }

    [Fact]
    public void This_and_all_following_makes_two_series()
    {
        var result = Samples.Editor.SplitEventSeries(Series, "20270405T070000Z", "new-uid", new() { Title = "Neues Team" }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["2027-03-22T09:00+01:00", "2027-03-29T11:00+02:00"], Starts(result.Original));
        Assert.Equal(["2027-04-05T09:00+02:00", "2027-04-19T09:00+02:00", "2027-04-26T09:00+02:00"], Starts(result.Following).Take(3));
        Assert.Equal("2027-05-31T09:00+02:00", Starts(result.Following)[^1]);
        Assert.Equal(("new-uid", "Neues Team"), (Samples.Parse(result.Following).Uid, Samples.ReadEvent(result.Following).Title));
        Assert.Equal(("series", "Team"), (Samples.Parse(result.Original).Uid, Samples.ReadEvent(result.Original).Title));
        Assert.DoesNotContain("THISANDFUTURE", result.Following + result.Original, StringComparison.Ordinal);
        Assert.Contains("X-FIRST;X-P=\"1;2\":a,b;c\r\n", result.Following, StringComparison.Ordinal);
        Assert.Contains("PRODID:-//cowlook//cowlook//EN\r\n", result.Following, StringComparison.Ordinal);
        Assert.Contains("PRODID:-//Example//Test//EN\r\n", result.Original, StringComparison.Ordinal);
        Assert.Contains("X-WR-CALNAME:Foreign\r\n", result.Original, StringComparison.Ordinal);
    }

    [Fact]
    public void A_split_divides_the_count_and_moves_the_time()
    {
        var text = Samples.Event("DTSTART;TZID=Europe/Berlin:20270104T090000", "DURATION:PT1H", "RRULE:FREQ=DAILY;COUNT=10",
            "EXDATE;TZID=Europe/Berlin:20270105T090000,20270110T090000", "RDATE;TZID=Europe/Berlin:20270104T200000,20270112T200000");
        var patch = new EventPatch { Times = (Samples.In(Berlin, "2027-01-08T11:00"), Samples.In(Berlin, "2027-01-08T12:30")) };
        var result = Samples.Editor.SplitEventSeries(text, "20270108T080000Z", "new", patch, ExceptionHandling.Shift, Samples.Context);
        Assert.Equal(["2027-01-04T09:00+01:00", "2027-01-04T20:00+01:00", "2027-01-06T09:00+01:00", "2027-01-07T09:00+01:00"], Starts(result.Original));
        Assert.Equal(["2027-01-08T11:00+01:00", "2027-01-09T11:00+01:00", "2027-01-11T11:00+01:00", "2027-01-12T11:00+01:00",
            "2027-01-12T22:00+01:00", "2027-01-13T11:00+01:00"], Starts(result.Following));
        Assert.Contains("COUNT=4", result.Original, StringComparison.Ordinal);
        Assert.Contains("COUNT=6", result.Following, StringComparison.Ordinal);
        AssertProblem(CalendarEditProblem.IsFirstOccurrence,
            () => Samples.Editor.SplitEventSeries(text, "20270104T080000Z", "new", patch, ExceptionHandling.Shift, Samples.Context));
    }

    [Fact]
    public void An_extra_date_cannot_start_a_new_series_in_the_middle_of_the_rule()
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "RRULE:FREQ=WEEKLY;COUNT=4", "RDATE:20270106T090000Z,20270901T090000Z");
        AssertProblem(CalendarEditProblem.RecurrenceUnsupported,
            () => Samples.Editor.SplitEventSeries(text, "20270106T090000Z", "new", new(), ExceptionHandling.Fail, Samples.Context));
        var afterwards = Samples.Editor.SplitEventSeries(text, "20270901T090000Z", "new", new(), ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["2027-09-01T09:00Z"], Starts(afterwards.Following));
        Assert.Equal(5, Starts(afterwards.Original).Count);
        Assert.Contains("COUNT=4", afterwards.Original, StringComparison.Ordinal);
    }

    [Fact]
    public void A_room_is_invited_in_the_role_in_which_SOGo_books_it()
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "ORGANIZER;CN=Me:mailto:me@example.org", "ATTENDEE;CUTYPE=ROOM;ROLE=REQ-PARTICIPANT;PARTSTAT=ACCEPTED:mailto:small@example.org");
        var edited = Samples.Editor.UpdateEvent(text,
            new() { Attendees = [new("small@example.org", "Small"), new("van@example.org", "Van", Kind: AttendeeKind.Resource)] }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["+ATTENDEE;CN=Van;CUTYPE=RESOURCE;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:van@example.org"], TextDifference.Between(text, edited));
    }

    [Fact]
    public void Attendees_keep_their_answers()
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "SEQUENCE:4", "ORGANIZER;CN=Me:mailto:me@example.org",
            "ATTENDEE;PARTSTAT=ACCEPTED;CN=Ann;X-A=1:mailto:ann@example.org", "ATTENDEE;PARTSTAT=DECLINED:MAILTO:Bob@example.org");
        var edited = Samples.Editor.UpdateEvent(text,
            new() { Attendees = [new("ann@example.org", "Ann"), new("cid@example.org", "Cid, Jr.", AttendeeRole.Optional)] }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["-ATTENDEE;PARTSTAT=DECLINED:MAILTO:Bob@example.org",
            "+ATTENDEE;CN=\"Cid, Jr.\";CUTYPE=INDIVIDUAL;ROLE=OPT-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:cid@example.org"],
            TextDifference.Between(text, edited));

        // Without attendees it is no meeting any more, so the organiser goes too.
        var alone = Samples.Editor.UpdateEvent(text, new() { Attendees = [] }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(["-ORGANIZER;CN=Me:mailto:me@example.org", "-ATTENDEE;PARTSTAT=ACCEPTED;CN=Ann;X-A=1:mailto:ann@example.org",
            "-ATTENDEE;PARTSTAT=DECLINED:MAILTO:Bob@example.org"], TextDifference.Between(text, alone));
    }

    [Theory]
    [InlineData("me@example.org", 5)]
    [InlineData("other@example.org", 4)]
    public void Only_the_organiser_raises_the_sequence_and_only_for_what_matters(string organizer, int expected)
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "DTEND:20270104T100000Z", "SEQUENCE:4", $"ORGANIZER:mailto:{organizer}", "ATTENDEE:mailto:ann@example.org");
        var start = EventTime.Utc(Instant.FromUtc(2027, 1, 4, 11, 0));
        var moved = Samples.Editor.UpdateEvent(text, new() { Times = (start, start) }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(expected, Samples.ReadEvent(moved).Sequence);
        var described = Samples.Editor.UpdateEvent(text, new() { Description = "x" }, ExceptionHandling.Fail, Samples.Context);
        Assert.Equal(4, Samples.ReadEvent(described).Sequence);
    }

    [Fact]
    public void An_answer_changes_the_own_line_only()
    {
        var text = Samples.Calendar("BEGIN:VEVENT", "UID:m", "DTSTAMP:20260101T000000Z", "DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY;COUNT=3", "ORGANIZER:mailto:olga@example.com",
            "ATTENDEE;RSVP=TRUE;PARTSTAT=NEEDS-ACTION;CN=Me:mailto:me@example.org", "ATTENDEE;PARTSTAT=NEEDS-ACTION:mailto:ann@example.org", "END:VEVENT");
        var accepted = Samples.Editor.SetResponse(text, null, "Me@example.org", ResponseStatus.Accepted, Samples.Context);
        Assert.Equal(["-ATTENDEE;RSVP=TRUE;PARTSTAT=NEEDS-ACTION;CN=Me:mailto:me@example.org", "+ATTENDEE;PARTSTAT=ACCEPTED;CN=Me:mailto:me@example.org"],
            TextDifference.Between(text, accepted));
        Assert.Contains("DTSTAMP:20260101T000000Z", accepted, StringComparison.Ordinal);
        Assert.Same(accepted, Samples.Editor.SetResponse(accepted, null, "me@example.org", ResponseStatus.Accepted, Samples.Context));

        var one = Samples.Editor.SetResponse(accepted, "20270105T090000Z", "me@example.org", ResponseStatus.Declined, Samples.Context);
        Assert.Equal(["Accepted", "Declined", "Accepted"], Build(one).Select(item => item.Item.Attendees[0].Response.ToString()));
        AssertProblem(CalendarEditProblem.AttendeeNotFound, () => Samples.Editor.SetResponse(text, null, "x@example.org", ResponseStatus.Accepted, Samples.Context));
    }

    [Fact]
    public void Somebody_else_goes_until_the_person_answers_after_all()
    {
        var text = Samples.Calendar("BEGIN:VEVENT", "UID:m", "DTSTAMP:20260101T000000Z", "DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY;COUNT=3", "ORGANIZER:mailto:olga@example.com",
            "ATTENDEE;ROLE=OPT-PARTICIPANT;PARTSTAT=NEEDS-ACTION;CN=Me:mailto:me@example.org", "ATTENDEE;PARTSTAT=ACCEPTED:mailto:ann@example.org", "END:VEVENT");
        var ben = Samples.Editor.SendDelegate(text, null, "ME@example.org", new("ben@example.org", "Ben, Jr."), Samples.Context);
        Assert.Contains("ATTENDEE;ROLE=OPT-PARTICIPANT;PARTSTAT=DELEGATED;CN=Me;DELEGATED-TO=\"mailto:ben@example.org\":mailto:me@example.org", Unfold(ben), StringComparison.Ordinal);
        Assert.Contains("ATTENDEE;CN=\"Ben, Jr.\";ROLE=OPT-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE;DELEGATED-FROM=\"mailto:ME@example.org\":mailto:ben@example.org", Unfold(ben), StringComparison.Ordinal);
        Assert.Equal([ResponseStatus.Delegated, ResponseStatus.Accepted, ResponseStatus.NeedsAction], Samples.ReadEvent(ben).Attendees.Select(attendee => attendee.Response));

        // Ann goes instead of Ben, and is nobody else's guest any more. Then the person goes after all.
        var ann = Samples.Editor.SendDelegate(ben, null, "me@example.org", new("ann@example.org", null), Samples.Context);
        Assert.Equal(["me@example.org", "ann@example.org"], Samples.ReadEvent(ann).Attendees.Select(attendee => attendee.Address));
        var mine = Samples.Editor.SetResponse(ann, null, "me@example.org", ResponseStatus.Accepted, Samples.Context);
        Assert.Equal([("me@example.org", ResponseStatus.Accepted)], Samples.ReadEvent(mine).Attendees.Select(attendee => (attendee.Address, attendee.Response)));
        Assert.DoesNotContain("DELEGATED", mine, StringComparison.Ordinal);

        var one = Samples.Editor.SendDelegate(text, "20270105T090000Z", "me@example.org", new("ben@example.org", null), Samples.Context);
        Assert.Equal([2, 3, 2], Build(one).Select(item => item.Item.Attendees.Count));
        AssertProblem(CalendarEditProblem.AttendeeNotFound, () => Samples.Editor.SendDelegate(text, null, "x@example.org", new("ben@example.org", null), Samples.Context));

        static string Unfold(string folded) => folded.Replace("\r\n ", "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_split_meeting_is_a_new_invitation()
    {
        var text = Samples.Event("DTSTART:20270104T090000Z", "RRULE:FREQ=DAILY;COUNT=3", "SEQUENCE:7", "ORGANIZER:mailto:me@example.org", "ATTENDEE;PARTSTAT=ACCEPTED:mailto:ann@example.org");
        var result = Samples.Editor.SplitEventSeries(text, "20270105T090000Z", "new", new(), ExceptionHandling.Fail, Samples.Context);
        Assert.Contains("ATTENDEE;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:ann@example.org", result.Following, StringComparison.Ordinal);
        Assert.Equal((0, 8), (Samples.ReadEvent(result.Following).Sequence, Samples.ReadEvent(result.Original).Sequence));
        Assert.Contains("ATTENDEE;PARTSTAT=ACCEPTED:mailto:ann@example.org", result.Original, StringComparison.Ordinal);
    }

    [Fact]
    public void Floating_times_get_a_zone_for_servers_that_cannot_keep_them()
    {
        var text = Samples.Calendar("BEGIN:VEVENT", "UID:f", "DTSTART:20270322T090000", "DTEND:20270322T100000", "RRULE:FREQ=WEEKLY;UNTIL=20270405T090000",
            "EXDATE:20270329T090000", "END:VEVENT", "BEGIN:VEVENT", "UID:f", "RECURRENCE-ID:20270405T090000", "DTSTART:20270405T100000", "END:VEVENT");
        var zoned = Samples.Editor.ResolveFloatingTimes(text, DateTimeZoneProviders.Tzdb[Berlin]);
        Assert.Equal(["2027-03-22T09:00+01:00", "2027-04-05T10:00+02:00"], Starts(zoned));
        Assert.Contains("UNTIL=20270405T070000Z", zoned, StringComparison.Ordinal);
        Assert.Equal(1, Count(zoned, "BEGIN:VTIMEZONE"));
        Assert.DoesNotContain(Samples.Parse(zoned).Events, item => item.Start.Kind == TimeKind.Floating);
        var allDay = Samples.Event("DTSTART;VALUE=DATE:20270104");
        Assert.Same(allDay, Samples.Editor.ResolveFloatingTimes(allDay, DateTimeZoneProviders.Tzdb[Berlin]));
    }

    [Fact]
    public void A_new_event_can_be_read_back()
    {
        var text = Samples.Editor.CreateEvent(new()
        {
            Uid = "0197f0c0",
            Title = "Team, meeting",
            Start = Samples.In(Berlin, "2026-12-28T10:00"),
            End = Samples.In(Berlin, "2026-12-28T11:00"),
            Location = "Room 2",
            Description = "Line 1\nLine 2",
            Classification = Classification.Private,
            Categories = ["Work"],
            Reminders = [new(null, Duration.FromMinutes(-15))],
            Recurrence = new(new(RecurrencePatternType.Weekly, 2) { DaysOfWeek = [IsoDayOfWeek.Wednesday, IsoDayOfWeek.Monday] }, new(new(2027, 6, 30), null)),
            Organizer = new("me@example.org", "Me", null),
            Attendees = [new("ben@example.org", "Ben Carter")]
        }, Samples.Context);
        Assert.Contains("RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;WKST=MO;UNTIL=20270630T215959Z\r\n", text, StringComparison.Ordinal);
        Assert.Contains("DTSTAMP:20270102T030405Z\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("METHOD", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SEQUENCE", text, StringComparison.Ordinal);
        var content = Samples.Parse(text);
        Assert.Equal((ParseStatus.Ok, "0197f0c0"), (content.Status, content.Uid));
        var item = content.Events.Single();
        Assert.Equal(("Team, meeting", "Line 1\nLine 2", "Room 2", Classification.Private), (item.Title, item.Description, item.Location, item.Classification));
        Assert.Equal(("me@example.org", "ben@example.org", true), (item.Organizer!.Address, item.Attendees[0].Address, item.Attendees[0].IsResponseRequested));
        Assert.Equal(Duration.FromMinutes(-15), item.Reminders.Single().Offset);
        Assert.Equal((2, new LocalDate(2027, 6, 30)), (item.Recurrence!.Pattern!.Interval, item.Recurrence.Range!.Until));
        Assert.True(text.IndexOf("BEGIN:VTIMEZONE", StringComparison.Ordinal) < text.IndexOf("BEGIN:VEVENT", StringComparison.Ordinal));
    }

    [Fact]
    public void A_new_all_day_event_has_dates()
    {
        var text = Samples.Editor.CreateEvent(new() { Uid = "d", Start = Samples.Day(2027, 1, 4), End = Samples.Day(2027, 1, 6), ShowAs = ShowAs.Free }, Samples.Context);
        Assert.Contains("DTSTART;VALUE=DATE:20270104\r\nDTEND;VALUE=DATE:20270106\r\n", text, StringComparison.Ordinal);
        Assert.Contains("TRANSP:TRANSPARENT\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("VTIMEZONE", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Unusual_rules_survive_every_edit_that_does_not_touch_them()
    {
        var text = Samples.Event("DTSTART:20270115T090000Z", "RRULE:FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-2,11");
        Assert.Equal(["+SUMMARY:x"], TextDifference.Between(text, Samples.Editor.UpdateEvent(text, new() { Title = "x" }, ExceptionHandling.Fail, Samples.Context)));
        var twoRules = Samples.Event("DTSTART:20270115T090000Z", "RRULE:FREQ=DAILY", "RRULE:FREQ=WEEKLY");
        AssertProblem(CalendarEditProblem.RecurrenceUnsupported, () => Samples.Editor.UpdateEvent(twoRules,
            new() { Recurrence = new(new(new(RecurrencePatternType.Daily, 1), RecurrenceRange.Never)) }, ExceptionHandling.Fail, Samples.Context));
        AssertProblem(CalendarEditProblem.RecurrenceUnsupported, () => Samples.Editor.TruncateSeries(twoRules, "20270116T090000Z", Samples.Context));
        Assert.NotNull(Samples.Editor.DeleteOccurrence(twoRules, "20270116T090000Z", Samples.Context));
    }

    [Fact]
    public void An_occurrence_the_organiser_sent_on_its_own_takes_the_place_of_the_old_one()
    {
        var series = Samples.Event("DTSTART:20270104T090000Z", "DTEND:20270104T100000Z", "RRULE:FREQ=WEEKLY;COUNT=3", "SUMMARY:Stand-up");
        var message = Samples.Calendar("METHOD:REQUEST", "BEGIN:VTIMEZONE", "TZID:Office", "BEGIN:STANDARD", "DTSTART:20200101T000000", "TZOFFSETFROM:+0100", "TZOFFSETTO:+0100",
            "END:STANDARD", "END:VTIMEZONE", "BEGIN:VEVENT", "UID:sample@example.org", "DTSTAMP:20270105T000000Z", "SEQUENCE:4", "RECURRENCE-ID:20270111T090000Z",
            "DTSTART;TZID=Office:20270112T100000", "DTEND;TZID=Office:20270112T110000", "SUMMARY:Moved", "X-MAILER:keep", "END:VEVENT");
        var merged = Samples.Editor.MergeOccurrences(series, message, Samples.Context);
        Assert.Equal(["2027-01-04T09:00Z", "2027-01-12T10:00+01:00", "2027-01-18T09:00Z"], Starts(merged));
        Assert.Equal((1, 1, 1, 0), (Count(merged, "SEQUENCE:4"), Count(merged, "X-MAILER:keep"), Count(merged, "TZID:Office"), Count(merged, "METHOD:REQUEST")));

        // The next message replaces it, and the zone is defined once.
        var again = Samples.Editor.MergeOccurrences(merged, message.Replace("Moved", "Moved again", StringComparison.Ordinal), Samples.Context);
        Assert.Equal((0, 1, 1), (Count(again, "SUMMARY:Moved"), Count(again, "SUMMARY:Moved again"), Count(again, "TZID:Office")));
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCARD\r\nEND:VCARD\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:1\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")]
    [InlineData("BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:1\r\nDTSTART:20270104\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:2\r\nDTSTART:20270104\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n")]
    public void Text_that_cannot_be_read_is_not_edited(string text) =>
        AssertProblem(CalendarEditProblem.Unreadable, () => Samples.Editor.UpdateEvent(text, new() { Title = "x" }, ExceptionHandling.Fail, Samples.Context));

    [Fact]
    public void A_suggestion_names_the_meeting_the_new_time_and_only_the_one_who_asks()
    {
        var zone = NodaTime.DateTimeZoneProviders.Tzdb[Berlin];
        var times = (EventTime.Zoned(new(2027, 1, 6, 14, 0), zone), EventTime.Zoned(new(2027, 1, 6, 15, 0), zone));
        var text = Samples.Event("SEQUENCE:3", "DTSTART:20270104T090000Z", "DTEND:20270104T100000Z", "RRULE:FREQ=DAILY;COUNT=5", "SUMMARY:Budget", "DESCRIPTION:Secret", "X-OTHER:1",
            "ORGANIZER:mailto:boss@example.org", "ATTENDEE;CN=Me;RSVP=TRUE;PARTSTAT=ACCEPTED:mailto:me@example.org", "ATTENDEE:mailto:other@example.org", "BEGIN:VALARM", "ACTION:DISPLAY", "TRIGGER:-PT5M", "END:VALARM");
        var one = Samples.Editor.CreateProposal(text, "20270105T090000Z", "ME@example.org", times, Samples.Context);
        foreach (var line in new[] { "METHOD:COUNTER", "SEQUENCE:3", "RECURRENCE-ID:20270105T090000Z", "DTSTART;TZID=Europe/Berlin:20270106T140000", "SUMMARY:Budget", "ORGANIZER:mailto:boss@example.org",
            "ATTENDEE;CN=Me;PARTSTAT=TENTATIVE:mailto:me@example.org", "X-MS-OLK-ORIGINALSTART:20270105T090000Z", "DTSTAMP:20270102T030405Z" })
        {
            Assert.Contains($"{line}\r\n", one, StringComparison.Ordinal);
        }

        Assert.All(["RRULE:FREQ=DAILY", "Secret", "other@", "VALARM", "X-OTHER"], word => Assert.DoesNotContain(word, one, StringComparison.Ordinal));
        Assert.Equal((2, 2), (one.Split("BEGIN:VEVENT").Length, one.Split("BEGIN:VTIMEZONE").Length));
        var read = Samples.Parser.Parse(one, ParseLimits.Mail);
        Assert.Equal(("COUNTER", 3), (read.Method, Assert.Single(read.Events).Sequence));

        // For all of it the rule belongs to the suggestion.
        Assert.Contains("RRULE:FREQ=DAILY;COUNT=5\r\n", Samples.Editor.CreateProposal(text, null, "me@example.org", times, Samples.Context), StringComparison.Ordinal);
        AssertProblem(CalendarEditProblem.AttendeeNotFound, () => Samples.Editor.CreateProposal(text, null, "x@example.org", times, Samples.Context));
    }

    private static string Update(EventPatch patch) => Samples.Editor.UpdateEvent(Series, patch, ExceptionHandling.Fail, Samples.Context);

    private static void AssertUpdate(EventPatch patch, params string[] expected) => Assert.Equal(expected, TextDifference.Between(Series, Update(patch)));

    private static void AssertProblem(CalendarEditProblem expected, Action edit) => Assert.Equal(expected, Assert.Throws<CalendarEditException>(edit).Problem);

    /// <summary>The lines of a zone definition an edit added, which are checked elsewhere.</summary>
    private static IEnumerable<string> ZoneLines(string before, string after) => TextDifference.Between(before, after)
        .SkipWhile(line => line != "+BEGIN:VTIMEZONE").TakeWhile(line => line != "-DTEND;TZID=W. Europe Standard Time:20270322T100000");

    private static IReadOnlyList<Occurrence> Build(string text) =>
        Samples.Occurrences.Build(Samples.Parse(text), Samples.Window(2026, 2029), ExpansionLimits.Default).Items;

    private static List<string> Starts(string text) => [.. Build(text).Select(item => Samples.Format(item.Start))];

    private static int Count(string text, string line) => text.Split("\r\n").Count(item => item == line);
}
