using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Tests.CalendarSample;

namespace Cowlook.Tests;

/// <summary>What the form for an event makes of what somebody types (specs/ui-05, section 8).</summary>
public sealed class EventEditTests
{
    private const string Zone = "Europe/Berlin";

    [Fact]
    public void A_new_event_has_the_usual_values()
    {
        var edit = EventEdit.Create(CalendarId, new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 9, 30, 0), false, Zone, 15);
        Assert.False(edit.HasChanges);
        edit.Title = " Dentist ";
        var draft = edit.ToDraft();
        Assert.Equal(("Dentist", "busy", 15, "2026-12-14T09:00:00", "2026-12-14T09:30:00", Zone),
            (draft.Title, draft.ShowAs, draft.Reminders![0].MinutesBefore, draft.Start.Local, draft.End.Local, draft.Start.Zone));
        Assert.True(edit.HasChanges);
    }

    [Fact]
    public void Whole_days_end_inclusively_in_the_form_and_exclusively_in_the_request()
    {
        var edit = EventEdit.Create(CalendarId, new(2026, 12, 14), new(2026, 12, 17), true, Zone, 15);
        Assert.Equal((new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 16), "free", null), (edit.StartDate, edit.EndDate, edit.ShowAs, edit.Reminder));
        var draft = edit.ToDraft();
        Assert.Equal((new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 17), "date"), (draft.Start.Date!.Value, draft.End.Date!.Value, draft.Start.Kind));
        Assert.Null(draft.Reminders);
    }

    [Fact]
    public void Switching_whole_day_keeps_what_was_chosen_and_brings_the_times_back()
    {
        var edit = EventEdit.Create(CalendarId, new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 10, 0, 0), false, Zone, 15);
        edit.SetAllDay(true);
        Assert.Equal(("free", null), (edit.ShowAs, edit.Reminder));
        edit.SetAllDay(false);
        Assert.Equal(("busy", 15, new TimeOnly(9, 0), new TimeOnly(10, 0)), (edit.ShowAs, edit.Reminder, edit.StartTime, edit.EndTime));
        edit.SetShowAs("free");
        edit.SetReminder(60);
        edit.SetAllDay(true);
        edit.SetAllDay(false);
        Assert.Equal(("free", 60), (edit.ShowAs, edit.Reminder));
    }

    [Fact]
    public void The_end_follows_the_start_and_cannot_lie_before_it()
    {
        var edit = EventEdit.Create(CalendarId, new(2026, 12, 14, 23, 0, 0), new(2026, 12, 15, 1, 0, 0), false, Zone, 15);
        edit.MoveStart(new(2026, 12, 20), new(23, 30), DayOfWeek.Monday);
        Assert.Equal((new DateOnly(2026, 12, 21), new TimeOnly(1, 30)), (edit.EndDate, edit.EndTime));
        edit.EndDate = new(2026, 12, 20);
        Assert.False(edit.IsValid);
    }

    [Fact]
    public void A_change_names_only_what_is_different()
    {
        var reminder = new ReminderSummary("own", "display", 15, false, null);
        var mail = new ReminderSummary("mail", "email", 60, false, null);
        var own = new ReminderSummary("late", "email", 5, false, null);
        var detail = Detail(Event("2026-12-14T09:00", "2026-12-14T10:00", "Budget"), null, reminder, mail, own);
        var edit = EventEdit.Open(detail, "all", Zone, 15);
        Assert.False(edit.HasChanges);
        Assert.Equal(new EventPatch(), edit.ToPatch());
        Assert.Equal(60, edit.MailReminder);
        Assert.Equal([own], edit.OtherReminders);

        edit.Title = "Budget 2027";
        Assert.Equal(new EventPatch(Title: "Budget 2027"), edit.ToPatch());
        edit.Description = "";
        Assert.Equal("", edit.ToPatch().Description);
        edit.SetReminder(30);
        Assert.Equal([new ReminderDraft("late"), new ReminderDraft(MinutesBefore: 30), new ReminderDraft("mail")], edit.ToPatch().Reminders!);
        edit.SetReminder(null);
        Assert.Equal([new ReminderDraft("late"), new ReminderDraft("mail")], edit.ToPatch().Reminders!);
        edit.SetReminder(15);
        edit.MailReminder = 1440;
        Assert.Equal([new ReminderDraft("late"), new ReminderDraft("own"), new ReminderDraft(MinutesBefore: 1440, Action: "email")], edit.ToPatch().Reminders!);
        edit.MailReminder = 60;
        Assert.Null(edit.ToPatch().Reminders);
        edit.MoveStart(edit.StartDate, new(9, 30), DayOfWeek.Monday);
        Assert.Equal(("2026-12-14T09:30:00", "2026-12-14T10:30:00"), (edit.ToPatch().Start!.Local, edit.ToPatch().End!.Local));
        Assert.True(edit.CanShift);
    }

    [Fact]
    public void A_copy_is_a_new_event_with_everything_but_the_repetition()
    {
        var reminder = new ReminderSummary("own", "display", 45, false, null);
        var summary = Event("2026-12-14T15:00", "2026-12-14T16:00", "Budget") with
        {
            Start = new("zoned", "2026-12-14T09:00:00", "America/New_York"), End = new("zoned", "2026-12-14T10:00:00", "America/New_York"), Location = "Room 2", ShowAs = "free", Classification = "private"
        };
        var detail = Detail(summary, new Recurrence(new("daily"), Count: 3), reminder) with { Attendees = [new("ann@example.org", "Ann", "required", "individual", "accepted", false)] };
        var target = Guid.CreateVersion7();
        var copy = EventEdit.Duplicate(detail, target, keepsPeople: true, Zone, 15);
        Assert.Equal((true, true, target, "Budget", "Room 2", "free", 45, true), (copy.IsNew, copy.HasChanges, copy.CalendarId, copy.Title, copy.Location, copy.ShowAs, copy.Reminder, copy.IsPrivate));
        Assert.NotEqual(summary.EventId, copy.EventId);
        Assert.Null(copy.Recurrence);
        Assert.Equal([new MailAddress("Ann", "ann@example.org")], copy.Required);

        copy.Shift(new(1, 0, 30, 0));
        var draft = copy.ToDraft();
        Assert.Equal(("2026-12-15T09:30:00", "2026-12-15T10:30:00", "America/New_York"), (draft.Start.Local, draft.End.Local, draft.Start.Zone));
        Assert.False(EventEdit.Duplicate(detail, target, keepsPeople: false, Zone, 15).HasAttendees);

        // What a person has chosen stays when it becomes a whole day.
        copy.SetAllDay(true);
        Assert.Equal(("free", 45), (copy.ShowAs, copy.Reminder));
    }

    [Fact]
    public void An_event_keeps_the_zone_it_was_made_in()
    {
        var summary = Event("2026-12-14T15:00", "2026-12-14T16:00") with
        {
            Start = new("zoned", "2026-12-14T09:00:00", "America/New_York"), End = new("zoned", "2026-12-14T10:00:00", "America/New_York")
        };
        var edit = EventEdit.Open(Detail(summary), "all", Zone, 15);
        Assert.Equal((new TimeOnly(9, 0), "America/New_York"), (edit.StartTime, edit.Zone));
        edit.Zone = Zone;
        Assert.Equal(("2026-12-14T09:00:00", Zone), (edit.ToPatch().Start!.Local, edit.ToPatch().Start!.Zone));

        // Without a zone the display zone is what the person means.
        var utc = EventEdit.Open(Detail(summary with { Start = new("utc", Utc: DateTimeOffset.UnixEpoch), End = new("utc", Utc: DateTimeOffset.UnixEpoch) }), "all", Zone, 15);
        Assert.Equal((new TimeOnly(15, 0), Zone), (utc.StartTime, utc.Zone));
    }

    [Fact]
    public void The_repetition_of_a_series_is_changed_kept_or_ended()
    {
        var weekly = new Recurrence(RecurrencePatterns.For("weekly", new(2026, 12, 14), 1, DayOfWeek.Monday, ["friday"]), Rule: "FREQ=WEEKLY;BYDAY=MO,FR");
        var detail = Detail(Event("2026-12-14T09:00", "2026-12-14T10:00", key: "20261214T080000Z"), weekly);
        var edit = EventEdit.Open(detail, "all", Zone, 15);
        Assert.False(edit.HasChanges);
        edit.Recurrence = weekly with { Pattern = weekly.Pattern! with { DaysOfWeek = ["friday", "monday"] } };
        Assert.False(edit.HasChanges);
        edit.MoveStart(new(2026, 12, 15), new(9, 0), DayOfWeek.Monday);
        Assert.Equal(["tuesday", "friday"], edit.ToPatch().Recurrence!.Pattern!.DaysOfWeek!);
        Assert.False(edit.CanShift);
        edit.Recurrence = null;
        Assert.True(edit.StopsRepeating);

        // A rule of another program stays as long as nobody replaces it.
        var custom = EventEdit.Open(Detail(detail.Summary, new Recurrence(Rule: "FREQ=YEARLY;BYWEEKNO=20")), "all", Zone, 15);
        custom.Title = "New";
        Assert.Null(custom.ToPatch().Recurrence);
        Assert.False(custom.StopsRepeating);

        // One occurrence has no repetition to change.
        var one = EventEdit.Open(detail, "this", Zone, 15);
        Assert.False(one.CanRepeat);
        one.Title = "Only today";
        Assert.Equal(new EventPatch(Title: "Only today"), one.ToPatch());
    }

    [Fact]
    public void People_who_take_part_are_sent_as_a_whole_list()
    {
        var detail = Detail(Event("2026-12-14T09:00", "2026-12-14T10:00") with { HasAttendees = true, IsOrganizer = true }) with
        {
            Attendees = [new("me@example.test", null, "required", "individual", "accepted", true), new("anna@example.test", "Anna", "required", "individual", "accepted", false), new("ben@example.test", null, "optional", "individual", "needsAction", false)]
        };
        var edit = EventEdit.Open(detail, "all", Zone, 15);
        Assert.Equal(("anna@example.test", "ben@example.test"), (Assert.Single(edit.Required).Address, Assert.Single(edit.Optional).Address));
        Assert.Null(edit.ToPatch().Attendees);
        edit.Required = [.. edit.Required, new(null, "cleo@example.test")];
        Assert.Equal([new("anna@example.test", "Anna"), new("cleo@example.test"), new("ben@example.test", null, "optional")], edit.ToPatch().Attendees!);
    }

    [Fact]
    public void A_room_is_the_place_as_long_as_there_is_no_other()
    {
        BookableRoom small = new("small@example.test", "Small room", "room"), large = new("large@example.test", "Large room", "room"), projector = new("projector@example.test", "Projector", "resource");
        var edit = EventEdit.Create(Guid.CreateVersion7(), new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 10, 0, 0), isAllDay: false, Zone, 15);
        edit.SetRoom(projector, true);
        Assert.Equal(("", true, false), (edit.Location, edit.HasAttendees, edit.HasPeople));
        edit.SetRoom(small, true);
        edit.SetRoom(large, true);
        Assert.Equal("Small room", edit.Location);
        Assert.Equal([new("projector@example.test", "Projector", Kind: "resource"), new("small@example.test", "Small room", Kind: "room"), new("large@example.test", "Large room", Kind: "room")], edit.ToDraft().Attendees!);
        edit.SetRoom(small, false);
        Assert.Equal("Large room", edit.Location);
        edit.Location = "Large room, left table";
        edit.SetRoom(large with { Address = "LARGE@example.test" }, false);
        Assert.Equal(("Large room, left table", 1), (edit.Location, edit.Rooms.Count));
    }

    [Fact]
    public void A_booked_room_is_nobody_to_invite_and_changes_like_one()
    {
        var detail = Detail(Event("2026-12-14T09:00", "2026-12-14T10:00") with { HasAttendees = true, IsOrganizer = true }) with
        {
            Attendees = [new("anna@example.test", "Anna", "required", "individual", "accepted", false), new("small@example.test", null, "informational", "room", "accepted", false)]
        };
        var edit = EventEdit.Open(detail, "all", Zone, 15);
        Assert.Equal(("anna@example.test", 0), (Assert.Single(edit.Required).Address, edit.Optional.Count));
        Assert.Null(edit.ToPatch().Attendees);
        edit.SetRoom(Assert.Single(edit.Rooms), false);
        Assert.Equal([new("anna@example.test", "Anna")], edit.ToPatch().Attendees!);
        Assert.Single(EventEdit.Duplicate(detail, Guid.CreateVersion7(), keepsPeople: true, Zone, 15).Rooms);
        Assert.False(EventEdit.Duplicate(detail, Guid.CreateVersion7(), keepsPeople: false, Zone, 15).HasAttendees);
    }

    [Fact]
    public void An_online_meeting_is_the_place_as_long_as_there_is_no_other()
    {
        var address = MeetingAddress.Create("https://meet.example.org/{id}", null)!;
        Assert.Matches("^https://meet\\.example\\.org/[a-z2-9]{20}$", address);
        Assert.NotEqual(address, MeetingAddress.Create("https://meet.example.org/{id}", null));
        Assert.Equal("https://meet.example.net/room", MeetingAddress.Create("", "https://meet.example.net/room"));
        Assert.Null(MeetingAddress.Create("", null));

        var edit = EventEdit.Create(CalendarId, new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 9, 30, 0), false, Zone, 15);
        edit.SetMeeting(address);
        Assert.Equal((address, address), (edit.Location, edit.ToDraft().JoinUrl));
        edit.SetMeeting(null);
        Assert.Equal(("", null), (edit.Location, edit.ToDraft().JoinUrl));
        edit.Location = "Room 1";
        edit.SetMeeting(address);
        Assert.Equal("Room 1", edit.Location);
    }

    [Fact]
    public void Links_and_categories_are_sent_only_when_they_change()
    {
        var detail = Detail(Event("2026-12-14T09:00", "2026-12-14T10:00") with { Categories = ["Travel"], JoinUrl = "https://meet.example.org/a" }) with
        {
            Attachments = [new("Plan", null, "https://example.org/plan", null), new("notes.txt", "text/plain", null, 5, "f1")]
        };
        var edit = EventEdit.Open(detail, "all", Zone, 15);
        Assert.Equal(new(), edit.ToPatch());
        Assert.Equal(("https://example.org/plan", "f1"), (Assert.Single(edit.Links).Address, Assert.Single(edit.Files).FileId));
        edit.Links = [];
        edit.Categories = ["Travel", "Important"];
        edit.SetMeeting(null);
        var patch = edit.ToPatch();
        Assert.Equal((0, 2, ""), (patch.Links!.Count, patch.Categories!.Count, patch.JoinUrl));
        Assert.True(edit.CollidesWith(detail with { Summary = detail.Summary with { Categories = [] } }));
        Assert.False(edit.CollidesWith(detail with { Summary = detail.Summary with { Title = "Other" } }));

        var copy = EventEdit.Duplicate(detail, CalendarId, keepsPeople: false, Zone, 15).ToDraft();
        Assert.Equal(("Travel", "https://meet.example.org/a", "Plan"), (Assert.Single(copy.Categories!), copy.JoinUrl, Assert.Single(copy.Links!).Name));
    }

    [Fact]
    public void Addresses_of_the_calendar_can_be_read_back()
    {
        Assert.Equal("calendar/workweek/2026-12-14", CalendarAddress.Of(CalendarView.WorkWeek, new(2026, 12, 14)));
        Assert.Equal("calendar/day/2026-12-14?days=3", CalendarAddress.Of(CalendarView.Day, new(2026, 12, 14), 3));
        Assert.Equal(new CalendarAddress(CalendarView.WorkWeek, new(2026, 12, 14)), CalendarAddress.Parse("calendar/workweek/2026-12-14"));
        Assert.Equal(new CalendarAddress(CalendarView.Day, new(2026, 12, 14), 3), CalendarAddress.Parse("calendar/day/2026-12-14?days=3#x"));
        Assert.Equal(new CalendarAddress(EventId: CalendarId, OccurrenceKey: "2026+1", Edit: "this"), CalendarAddress.Parse(CalendarAddress.Of(CalendarId, "2026+1", "this")));
        Assert.Equal(new CalendarAddress(IsNew: true, Start: new(2026, 12, 14, 9, 0, 0), End: new(2026, 12, 14, 10, 0, 0)),
            CalendarAddress.Parse(CalendarAddress.ForNewEvent(new(2026, 12, 14, 9, 0, 0), new(2026, 12, 14, 10, 0, 0))));
        Assert.Equal(new(), CalendarAddress.Parse("calendar"));
        Assert.Equal(new(), CalendarAddress.Parse("calendar/7/2026-12-14"));
        Assert.Equal(new(), CalendarAddress.Parse("calendar/week/tomorrow"));
        Assert.Null(CalendarAddress.Parse("mail"));
        Assert.Equal($"calendar/event/{CalendarId}?occ=20261214T080000Z&edit=this", CalendarAddress.Of(CalendarId, "20261214T080000Z", "this"));
    }
}
