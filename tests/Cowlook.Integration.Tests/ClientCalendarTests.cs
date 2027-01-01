using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;
using Tab = Cowlook.Integration.Tests.ClientTests.Tab;

namespace Cowlook.Integration.Tests;

/// <summary>Calendar, reminders and invitations of the browser application against the real API and a calendar server.</summary>
public sealed class ClientCalendarTests(CowlookServer server)
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_event_is_made_moved_changed_and_deleted()
    {
        var (user, tab) = await OpenAsync();
        using var first = tab;
        var calendar = Assert.Single(tab.Calendar.Calendars);
        Assert.Equal(calendar, tab.Calendar.DefaultCalendar);

        var edit = EventEdit.Create(calendar.Id, new(2027, 1, 5, 9, 0, 0), new(2027, 1, 5, 9, 30, 0), false, tab.Calendar.Zone, 15);
        (edit.Title, edit.Location) = ("Dentist", "Main Street 1");
        var created = await tab.Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft());
        Assert.True(created.IsDone, created.Code);
        var item = Assert.Single(tab.Calendar.Items);
        Assert.Equal(("Dentist", new DateTime(2027, 1, 5, 9, 0, 0), false, true), (item.Event.Title, item.Start, item.IsPending, item.Event.CanEdit));

        // The same request again, as after a lost answer.
        Assert.Equal(edit.EventId, (await tab.Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft())).Event!.Summary.EventId);
        Assert.Single(tab.Calendar.Items);

        Assert.True((await tab.Calendar.MoveAsync(new(item, item.Start.AddDays(1).AddHours(2), item.End.AddDays(1).AddHours(3)), "all")).IsDone);
        var moved = Assert.Single(tab.Calendar.Items);
        Assert.Equal((new DateTime(2027, 1, 6, 11, 0, 0), new DateTime(2027, 1, 6, 12, 30, 0)), (moved.Start, moved.End));

        // Somebody else has the event open and changes the title after it was changed here.
        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        var form = EventEdit.Open((await other.Calendar.GetAsync(edit.EventId, null))!, "all", tab.Calendar.Zone, 15);
        Assert.Equal((15, "Main Street 1"), (form.Reminder, form.Location));
        var mine = EventEdit.Open((await tab.Calendar.GetAsync(edit.EventId, null))!, "all", tab.Calendar.Zone, 15);
        mine.Title = "Dentist, second visit";
        Assert.True((await tab.Calendar.SaveAsync(mine)).IsDone);
        form.Title = "Dental surgery";
        var refused = await other.Calendar.SaveAsync(form);
        Assert.Equal((ProblemCodes.StateMismatch, "Dentist, second visit"), (refused.Code, refused.Current?.Summary.Title));
        var overwritten = await other.Calendar.SaveAsync(form, overwrites: true);
        Assert.Equal("Dental surgery", overwritten.Event?.Summary.Title);

        await tab.Calendar.ReloadAsync();
        Assert.True((await tab.Calendar.DeleteAsync(tab.Calendar.Items[0].Event, "all")).IsDone);
        Assert.Empty(tab.Calendar.Items);
        Assert.Null(await tab.Calendar.GetAsync(edit.EventId, null));
    }

    [Fact]
    public async Task Whole_days_keep_their_dates()
    {
        var (_, tab) = await OpenAsync();
        using var open = tab;
        var edit = EventEdit.Create(tab.Calendar.DefaultCalendar!.Id, new(2027, 1, 5), new(2027, 1, 8), true, tab.Calendar.Zone, 15);
        edit.Title = "Trip";
        Assert.True((await tab.Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft())).IsDone);
        var item = Assert.Single(tab.Calendar.Items);
        Assert.Equal((true, Monday.AddDays(1), Monday.AddDays(3), "free"), (item.IsBar, item.FirstDay, item.LastDay, item.Event.ShowAs));
        Assert.True((await tab.Calendar.MoveAsync(new(item, item.Start.AddDays(-1), item.End.AddDays(-1)), "all")).IsDone);
        Assert.Equal((Monday, Monday.AddDays(2)), (tab.Calendar.Items[0].FirstDay, tab.Calendar.Items[0].LastDay));
    }

    [Fact]
    public async Task A_series_is_changed_in_part_and_as_a_whole()
    {
        var (_, tab) = await OpenAsync();
        using var open = tab;
        var edit = EventEdit.Create(tab.Calendar.DefaultCalendar!.Id, new(2027, 1, 4, 9, 0, 0), new(2027, 1, 4, 10, 0, 0), false, tab.Calendar.Zone, null);
        edit.Title = "Stand-up";
        edit.Recurrence = new(RecurrencePatterns.For("daily", Monday, 1, DayOfWeek.Monday), Count: 7);
        Assert.True((await tab.Calendar.CreateAsync(edit.EventId, edit.CalendarId, edit.ToDraft())).IsDone);
        Assert.Equal([9, 9, 9, 9, 9, 9, 9], Hours(tab));

        // One occurrence.
        Assert.True((await tab.Calendar.MoveAsync(Later(tab, 1, 3), "this")).IsDone);
        Assert.Equal([9, 12, 9, 9, 9, 9, 9], Hours(tab));
        Assert.Equal("exception", tab.Calendar.Items[1].Event.Kind);

        // The whole series asks what becomes of that one.
        var move = Later(tab, 0, 1);
        var question = await tab.Calendar.MoveAsync(move, "all");
        Assert.Equal((ProblemCodes.ExceptionsAffected, 1), (question.Code, question.Count));
        Assert.Equal([9, 12, 9, 9, 9, 9, 9], Hours(tab));
        Assert.True((await tab.Calendar.MoveAsync(move, "all", "drop")).IsDone);
        Assert.Equal([10, 10, 10, 10, 10, 10, 10], Hours(tab));

        // From the fifth day on.
        Assert.True((await tab.Calendar.MoveAsync(Later(tab, 4, 2), "following")).IsDone);
        Assert.Equal([10, 10, 10, 10, 12, 12, 12], Hours(tab));
        Assert.Equal(2, tab.Calendar.Items.Select(item => item.Event.EventId).Distinct().Count());
        Assert.True((await tab.Calendar.DeleteAsync(tab.Calendar.Items[2].Event, "following")).IsDone);
        Assert.Equal([10, 10, 12, 12, 12], Hours(tab));

        // The first part ends before the change, so the rule of the form is what is left of it.
        var series = EventEdit.Open((await tab.Calendar.GetAsync(tab.Calendar.Items[0].Event.EventId, null))!, "all", tab.Calendar.Zone, null);
        series.Recurrence = null;
        Assert.True(series.StopsRepeating);
        Assert.True((await tab.Calendar.SaveAsync(series)).IsDone);
        Assert.Equal([10, 12, 12, 12], Hours(tab));
        Assert.False(tab.Calendar.Items[0].Event.IsRecurring);
    }

    [Fact]
    public async Task Calendars_are_added_hidden_and_ordered_and_other_tabs_follow()
    {
        var (user, tab) = await OpenAsync();
        using var open = tab;
        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await other.Calendar.OpenAsync();
        await other.Calendar.ShowAsync(Monday, Monday.AddDays(7));
        var listening = other.Live.RunAsync();
        await Task.Delay(500, _token);

        Assert.True(await tab.Calendar.CreateCalendarAsync("Work", Swatch.ColorOf("green")));
        var work = tab.Calendar.Calendars.Single(calendar => calendar.Name == "Work");
        Assert.Equal("green", Swatch.Match(work.Color));
        var draft = new EventDraft(EventTimes.At(new(2027, 1, 5, 9, 0, 0), tab.Calendar.Zone), EventTimes.At(new(2027, 1, 5, 10, 0, 0), tab.Calendar.Zone), "Review");
        Assert.True((await tab.Calendar.CreateAsync(Guid.CreateVersion7(), work.Id, draft)).IsDone);
        await WaitAsync(() => other.Calendar.Items.Any(item => item.Event.Title == "Review"));

        var review = tab.Calendar.Items.Single(item => item.Event.Title == "Review").Event;
        var form = EventEdit.Open((await tab.Calendar.GetAsync(review.EventId, null))!, "all", tab.Calendar.Zone, null);
        form.CalendarId = tab.Calendar.DefaultCalendar!.Id;
        Assert.Equal((true, true, false), (form.HasChanges, form.ChangesCalendar, form.ChangesEvent));
        Assert.True((await tab.Calendar.MoveToAsync(review, form.CalendarId)).IsDone);
        Assert.Equal((review.EventId, form.CalendarId), (tab.Calendar.Items[0].Event.EventId, tab.Calendar.Items[0].Event.CalendarId));
        Assert.True((await tab.Calendar.MoveToAsync(tab.Calendar.Items[0].Event, work.Id)).IsDone);

        await tab.Calendar.MoveCalendarAsync(work.Id, -1);
        Assert.Equal("Work", tab.Calendar.Calendars[0].Name);
        await tab.Calendar.ShowOnlyAsync(tab.Calendar.Calendars[1].Id);
        Assert.Empty(tab.Calendar.Items);
        await WaitAsync(() => other.Calendar.Items.Count == 0 && other.Calendar.Calendars[0].Name == "Work");
        await tab.Calendar.SetVisibleAsync(work.Id, true);
        Assert.Single(tab.Calendar.Items);

        Assert.True(await tab.Calendar.DeleteCalendarAsync(work.Id));
        Assert.Single(tab.Calendar.Calendars);
        await other.Session.SignOutAsync();
        await listening.WaitAsync(TimeSpan.FromSeconds(10), _token);
    }

    [Fact]
    public async Task How_the_calendar_is_shown_is_remembered()
    {
        var (user, tab) = await OpenAsync();
        using var open = tab;
        Assert.Equal((CalendarView.Week, 30, 15, false), (tab.Settings.Calendar.View, tab.Settings.Calendar.SlotMinutes, tab.Settings.Calendar.DefaultReminder, tab.Settings.Calendar.ShowWeekNumbers));
        await tab.Settings.SetCalendarAsync(new(FirstDayOfWeek: "sunday", WorkDays: ["wednesday", "monday"], WorkingHours: new("07:30"), TimeScaleMinutes: 15, DefaultReminderMinutes: -1, ShowWeekNumbers: true));

        // Two clicks in quick succession are two changes.
        await Task.WhenAll(tab.Settings.SetCalendarAsync(null, new("day", 3)), tab.Settings.SetCalendarAsync(new(ShowDeclined: true)));

        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        var calendar = other.Settings.Calendar;
        Assert.Equal((CalendarView.Day, 3, DayOfWeek.Sunday, 15, null, true), (calendar.View, calendar.DayCount, calendar.FirstDayOfWeek!.Value, calendar.SlotMinutes, calendar.DefaultReminder, calendar.ShowWeekNumbers));
        Assert.True(calendar.ShowDeclined);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Wednesday], calendar.WorkDays);
        Assert.Equal((new TimeOnly(7, 30), new TimeOnly(17, 0)), (calendar.WorkStart, calendar.WorkEnd));

        await other.Settings.SetCalendarAsync(new(WorkDays: []));
        Assert.True(other.Settings.HasWriteError);
        await other.Settings.SetCalendarAsync(new(WorkingHours: new("7 o'clock")));
        Assert.True(other.Settings.HasWriteError);
    }

    [Fact]
    public async Task Reminders_are_shown_put_off_and_dismissed_in_every_tab()
    {
        var (user, tab) = await OpenAsync();
        using var open = tab;
        var start = tab.Calendar.Now.AddMinutes(5);
        var draft = new EventDraft(EventTimes.At(start, tab.Calendar.Zone), EventTimes.At(start.AddMinutes(30), tab.Calendar.Zone), "Soon", Reminders: [new(MinutesBefore: 15)]);
        Assert.True((await tab.Calendar.CreateAsync(Guid.CreateVersion7(), tab.Calendar.DefaultCalendar!.Id, draft)).IsDone);
        await tab.Reminders.LoadAsync();
        var reminder = Assert.Single(tab.Reminders.Due);
        Assert.Equal(("Soon", "event"), (reminder.Title, reminder.Kind));

        using var other = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await other.Session.LoadAsync();
        await other.Reminders.LoadAsync();
        var listening = other.Live.RunAsync();
        await Task.Delay(500, _token);
        Assert.Single(other.Reminders.Due);
        await tab.Reminders.SnoozeAsync([reminder.Id], 10);
        Assert.Empty(tab.Reminders.Due);
        await WaitAsync(() => other.Reminders.Due.Count == 0);

        await tab.Reminders.DismissAsync([reminder.Id]);
        await tab.Reminders.LoadAsync();
        Assert.Empty(tab.Reminders.Due);
        Assert.False(tab.Reminders.HasError);
        await other.Session.SignOutAsync();
        await listening.WaitAsync(TimeSpan.FromSeconds(10), _token);
    }

    [Fact]
    public async Task An_invitation_is_answered_from_the_mail_and_a_cancellation_takes_effect_when_it_is_opened()
    {
        var (user, tab) = await OpenAsync();
        using var open = tab;
        await user.DeliverAsync(server, "INBOX", Invitations.Letter("REQUEST", user.Address, "meeting", "Budget"));
        var message = await FindMessageAsync(tab, "Budget");
        Assert.True(message.HasInvitation);
        Assert.Null(tab.Invitations.Find(message.Id).Card);
        var card = (await ReadInvitationAsync(tab, message.Id)).Card!;
        Assert.Equal(("request", "new", "needsAction"), (card.Method, card.State, card.MyResponse));
        Assert.Empty(tab.Calendar.Items);

        await tab.Invitations.RespondAsync(message.Id, "accepted");
        var answered = tab.Invitations.Find(message.Id);
        Assert.Equal((true, false, "accepted", false), (answered.HasAnswered, answered.HasError, answered.Card!.MyResponse, answered.Card.InformsOrganizer));
        await tab.Calendar.ReloadAsync();
        var item = Assert.Single(tab.Calendar.Items);
        Assert.Equal(("Budget", false, true), (item.Event.Title, item.Event.CanEdit, item.Event.CanRespond));

        // The answer can be changed in the calendar as well.
        Assert.True((await tab.Calendar.RespondAsync(item.Event, "tentative", isSeries: true)).IsDone);
        Assert.Equal("tentative", tab.Calendar.Items[0].Event.MyResponse);

        await user.DeliverAsync(server, "INBOX", Invitations.Letter("CANCEL", user.Address, "meeting", "Budget is off", sequence: 1, stamp: "20261222T080000Z"));
        var cancellation = await FindMessageAsync(tab, "Budget is off");
        Assert.True((await ReadInvitationAsync(tab, cancellation.Id)).WasApplied);
        await tab.Calendar.ReloadAsync();
        Assert.Equal("cancelled", tab.Calendar.Items[0].Event.Status);
        await tab.Invitations.RemoveAsync(cancellation.Id);
        Assert.False(tab.Invitations.Find(cancellation.Id).HasError);
        await tab.Calendar.ReloadAsync();
        Assert.Empty(tab.Calendar.Items);
    }

    [Fact]
    public async Task An_invitation_is_answered_from_the_list_unless_its_card_has_more_to_say()
    {
        var (user, tab) = await OpenAsync();
        using var open = tab;
        await user.DeliverAsync(server, "INBOX", Invitations.Letter("REQUEST", user.Address, "meeting", "Budget"));
        var first = await FindMessageAsync(tab, "Budget");
        var card = await tab.Invitations.AnswerUnseenAsync(first.Id, "tentative");
        Assert.Equal(("current", "tentative"), (card?.State, card?.MyResponse));
        await tab.Calendar.ReloadAsync();
        Assert.Equal("tentative", Assert.Single(tab.Calendar.Items).Event.MyResponse);

        // The same once more is no news for anybody. Another answer is a change of mind, which the card shows.
        Assert.Equal("tentative", (await tab.Invitations.AnswerUnseenAsync(first.Id, "tentative"))?.MyResponse);
        Assert.Null(await tab.Invitations.AnswerUnseenAsync(first.Id, "declined"));

        // The meeting moves. Whoever had answered sees what is different, and the first invitation is out of date.
        await user.DeliverAsync(server, "INBOX", Invitations.Letter("REQUEST", user.Address, "meeting", "Budget moves", ":20270105T090000Z", ":20270105T100000Z", sequence: 1, stamp: "20261221T080000Z"));
        var second = await FindMessageAsync(tab, "Budget moves");
        Assert.Null(await tab.Invitations.AnswerUnseenAsync(second.Id, "tentative"));
        await tab.Invitations.RespondAsync(second.Id, "accepted");
        Assert.Null(await tab.Invitations.AnswerUnseenAsync(first.Id, "accepted"));
        Assert.Equal("outdated", tab.Invitations.Find(first.Id).Card!.State);

        // Somebody else was invited.
        await user.DeliverAsync(server, "INBOX", Invitations.Letter("REQUEST", "somebody@example.org", "open", "Open house"));
        Assert.Null(await tab.Invitations.AnswerUnseenAsync((await FindMessageAsync(tab, "Open house")).Id, "accepted"));
        await tab.Calendar.ReloadAsync();
        Assert.Equal("accepted", Assert.Single(tab.Calendar.Items).Event.MyResponse);
    }

    private static int[] Hours(Tab tab) => [.. tab.Calendar.Items.Select(item => item.Start.Hour)];

    private static EventMove Later(Tab tab, int index, int hours) =>
        tab.Calendar.Items[index] is var item ? new(item, item.Start.AddHours(hours), item.End.AddHours(hours)) : throw new InvalidOperationException();

    private async Task<(TestUser User, Tab Tab)> OpenAsync()
    {
        var user = await TestUser.SignInAsync(server);
        await user.SynchronizeCalendarsAsync(server);
        var tab = new Tab(user.OpenBrowser(server, withApiHeaders: false));
        await tab.Session.LoadAsync();
        await tab.Calendar.OpenAsync();
        await tab.Calendar.ShowAsync(Monday, Monday.AddDays(7));
        return (user, tab);
    }

    private async Task<MessageSummary> FindMessageAsync(Tab tab, string subject)
    {
        await tab.Mail.ShowAsync(new());
        await tab.Mail.ReadAsync(0, 50, _token);
        return tab.Mail.LoadedRows.Select(row => row.Message).Single(message => message.Subject == subject);
    }

    private async Task<OpenInvitation> ReadInvitationAsync(Tab tab, Guid messageId)
    {
        await WaitAsync(() => tab.Invitations.Find(messageId) is { Card: not null } or { HasError: true });
        var open = tab.Invitations.Find(messageId);
        Assert.False(open.HasError, "The invitation could not be read.");
        return open;
    }

    private async Task WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 150 && !condition(); attempt++)
        {
            await Task.Delay(100, _token);
        }

        Assert.True(condition());
    }
}
