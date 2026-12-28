using System.Net;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

public sealed class ReminderTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Due_reminders_of_events_and_tasks_are_put_off_and_dismissed_for_every_browser()
    {
        using var client = await OpenAsync(server);
        var now = DateTimeOffset.UtcNow;
        var soon = await client.CreateEventAsync(new(Utc(now.AddMinutes(10)), Utc(now.AddMinutes(40)), "Soon", "Room 1", Reminders: [new(MinutesBefore: 1440), new(MinutesBefore: 15)]));
        await client.CreateEventAsync(new(Utc(now.AddHours(3)), Utc(now.AddHours(4)), "Later", Reminders: [new(MinutesBefore: 5)]));
        await client.CreateEventAsync(new(Utc(now.AddDays(-3)), Utc(now.AddDays(-3).AddHours(1)), "Long over", Reminders: [new(MinutesBefore: 5)]));
        await client.CreateEventAsync(new(Utc(now.AddDays(3)), Utc(now.AddDays(3).AddHours(1)), "Far away", Reminders: [new(MinutesBefore: 5)]));
        var task = await client.CreateTaskAsync(new("Call back", Reminders: [new(At: now.AddMinutes(-5))]));

        var items = await ListAsync();

        // The reminder of the day before is over as well, but the later one says all there is to say.
        Assert.Equal([("Soon", "due", "event"), ("Call back", "due", "task"), ("Later", "pending", "event")],
            items.OrderBy(item => item.State, StringComparer.Ordinal).ThenByDescending(item => item.Title, StringComparer.Ordinal).Select(item => (item.Title, item.State, item.Kind)));
        var reminder = items.Single(item => item.Title == "Soon");
        Assert.Equal((soon.Summary.EventId, "Room 1", now.AddMinutes(-5).ToUnixTimeSeconds()), (reminder.ItemId, reminder.Location, reminder.DueAt.ToUnixTimeSeconds()));
        Assert.Equal(task.Summary.TaskId, items.Single(item => item.Kind == "task").ItemId);

        using (var snoozed = await client.SendAsync("POST", "reminders/actions/snooze", new([reminder.Id], 30), Contract.ReminderSnoozeRequest))
        {
            Assert.Equal(HttpStatusCode.NoContent, snoozed.StatusCode);
        }

        var later = (await ListAsync()).Single(item => item.Id == reminder.Id);
        Assert.Equal("snoozed", later.State);
        Assert.InRange(later.DueAt, now.AddMinutes(29), now.AddMinutes(35));
        using (var dismissed = await client.SendAsync("POST", "reminders/actions/dismiss", new([.. items.Select(item => item.Id)]), Contract.ReminderDismissRequest))
        {
            Assert.Equal(HttpStatusCode.NoContent, dismissed.StatusCode);
        }

        Assert.Empty(await ListAsync());
        await client.SynchronizeAsync();
        Assert.Empty(await ListAsync());

        async Task<IReadOnlyList<DueReminder>> ListAsync() => (await client.GetAsync("reminders?zone=Europe/Berlin", Contract.ReminderListResponse)).Items;
    }

    [Fact]
    public async Task Nobody_touches_the_reminders_of_somebody_else()
    {
        using var victim = await OpenAsync(server);
        using var attacker = await OpenAsync(server);
        await victim.CreateTaskAsync(new("Private", Reminders: [new(At: DateTimeOffset.UtcNow.AddMinutes(-5))]));
        var reminder = Assert.Single((await victim.GetAsync("reminders?zone=UTC", Contract.ReminderListResponse)).Items);
        using var response = await attacker.SendAsync("POST", "reminders/actions/dismiss", new([reminder.Id, "nonsense", "a.b.c"]), Contract.ReminderDismissRequest);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(reminder, Assert.Single((await victim.GetAsync("reminders?zone=UTC", Contract.ReminderListResponse)).Items));
        using var invalid = await victim.Browser.GetAsync("api/v1/reminders?zone=Nowhere", _token);
        Assert.Equal(["zone"], (await invalid.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());

        // A calendar that must not remind is quiet.
        await victim.SendAsync("PATCH", $"calendars/{victim.Calendar.Id}", new(RemindersEnabled: false), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        Assert.Empty((await victim.GetAsync("reminders?zone=UTC", Contract.ReminderListResponse)).Items);
    }

    private static EventTime Utc(DateTimeOffset time) => new("utc", Utc: new DateTimeOffset(time.Year, time.Month, time.Day, time.Hour, time.Minute, time.Second, TimeSpan.Zero));
}
