using System.Net;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>Tasks, which live in calendars and look like lists.</summary>
public sealed class TaskTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private static readonly DateOnly Today = new(2026, 12, 28);

    [Fact]
    public async Task A_task_keeps_steps_and_notes_where_every_program_shows_them()
    {
        using var client = await OpenAsync(server);
        var created = await client.CreateTaskAsync(new("Paint the fence", "White, not grey", [new("Buy paint", true), new("Find a brush")], Due: Day(2027, 1, 8),
            Importance: "high", Reminders: [new(MinutesBefore: -540), new(At: new(2027, 1, 7, 8, 0, 0, TimeSpan.Zero))], MyDay: Today));
        var row = created.Summary;
        Assert.Equal(("Paint the fence", "high", true, 2, 1, Today, false), (row.Title, row.Importance, row.HasNotes, row.StepCount, row.CompletedStepCount, row.MyDay, row.IsCompleted));
        Assert.Equal(("White, not grey", new DateOnly(2027, 1, 8)), (created.Notes, row.Due!.Date));
        Assert.Equal([-540, null], created.Reminders.Select(reminder => reminder.MinutesBefore));
        Assert.Contains(@"DESCRIPTION:White\, not grey\n\n- [x] Buy paint\n- [ ] Find a brush", (await client.ReadRawAsync(row.TaskId))!.Replace("\n ", "", StringComparison.Ordinal));

        // Notes and steps share one field and still change on their own.
        var changed = await client.ChangeTaskAsync(row.TaskId, new(Steps: [new("Buy paint", true), new("Find a brush", true), new("Paint")]), row.Etag);
        Assert.Equal(("White, not grey", 3, 2), (changed.Notes, changed.Steps.Count, changed.Summary.CompletedStepCount));
        changed = await client.ChangeTaskAsync(row.TaskId, new(Notes: "", Importance: "normal", Clear: ["due", "myDay"], Reminders: []));
        Assert.Equal((null, 3, "normal", null, null), (changed.Notes, changed.Steps.Count, changed.Summary.Importance, changed.Summary.Due, changed.Summary.MyDay));
        Assert.Empty(changed.Reminders);
    }

    [Fact]
    public async Task Views_and_orders_work_over_all_lists()
    {
        using var client = await OpenAsync(server);
        var first = (await client.CreateTaskAsync(new("Alpha", Due: Day(2027, 1, 9), SortOrder: 2))).Summary;
        var second = (await client.CreateTaskAsync(new("beta", "Notes about zebras", Importance: "high", MyDay: Today, SortOrder: 1))).Summary;
        var third = (await client.CreateTaskAsync(new("Gamma", Due: Day(2027, 1, 7), MyDay: Today.AddDays(-1)))).Summary;
        await CompleteAsync(client, third.TaskId, null);
        var late = (await client.CreateTaskAsync(new("Delta", Due: Day(2027, 1, 2)))).Summary;

        Assert.Equal(["Delta", "beta", "Alpha"], await TitlesAsync(new(Today)));
        Assert.Equal(["Delta", "Alpha"], await TitlesAsync(new(Today, "planned", SortBy: "due")));
        Assert.Equal(["beta"], await TitlesAsync(new(Today, "myDay")));
        Assert.Equal(["beta"], await TitlesAsync(new(Today, "important")));
        Assert.Empty(await TitlesAsync(new(Today, "assigned")));
        Assert.Equal(["Gamma"], await TitlesAsync(new(Today, Status: "completed")));
        Assert.Equal(["beta"], await TitlesAsync(new(Today, Text: "ZEBRA note")));
        Assert.Equal(["Alpha", "beta", "Delta", "Gamma"], await TitlesAsync(new(Today, Status: "any", SortBy: "title")));
        var page = await client.QueryTasksAsync(new(Today, Status: "any", SortBy: "title", Position: 1, Limit: 1));
        Assert.Equal((4, 1, "beta"), (page.Total, page.CompletedTotal, Assert.Single(page.Items).Title));

        var lists = await client.GetAsync($"task-lists?today={Today:yyyy-MM-dd}", Contract.TaskListResponse);
        Assert.Equal((client.Calendar.Id, 3, true), (Assert.Single(lists.Items).CalendarId, lists.Items[0].OpenCount, lists.Items[0].IsDefault));
        Assert.Equal((1, 1, 2, 0, 3), (lists.Views["myDay"], lists.Views["important"], lists.Views["planned"], lists.Views["assigned"], lists.Views["all"]));

        // Between its new neighbours. Nothing of this is known to the calendar server.
        var etag = (await client.ChangeTaskAsync(late.TaskId, new(SortOrder: 1.5))).Summary.Etag;
        Assert.Equal(late.Etag, etag);
        Assert.Equal(["beta", "Delta", "Alpha"], await TitlesAsync(new(Today)));
        Assert.NotEqual(first.TaskId, second.TaskId);

        async Task<string[]> TitlesAsync(TaskQuery query) => [.. (await client.QueryTasksAsync(query)).Items.Select(task => task.Title)];
    }

    [Fact]
    public async Task A_whole_list_is_arranged_in_one_step()
    {
        using var client = await OpenAsync(server);
        var list = await client.SendAsync("POST", "calendars", new(Guid.CreateVersion7(), client.Calendar.AccountId, "Errands", HoldsEvents: false), Contract.CalendarCreateRequest, Contract.CalendarSummary);
        List<TaskSummary> tasks = [];
        foreach (var title in new[] { "One", "Two", "Three" })
        {
            tasks.Add((await client.CreateTaskAsync(new(title, MyDay: title == "Two" ? Today : null))).Summary);
        }

        using (var moved = await client.SendAsync("POST", $"tasks/{tasks[2].TaskId}/actions/move-task", new(list.Id), Contract.ItemMoveRequest))
        {
            Assert.True(moved.IsSuccessStatusCode);
        }

        // Over two lists, and with one that somebody has deleted meanwhile.
        Assert.Equal(HttpStatusCode.NoContent, await ArrangeAsync((tasks[1].TaskId, 1), (Guid.CreateVersion7(), 2), (tasks[2].TaskId, 3), (tasks[0].TaskId, 4)));
        Assert.Equal(["Two", "Three", "One"], await TitlesAsync());
        Assert.Equal(HttpStatusCode.NoContent, await ArrangeAsync((tasks[0].TaskId, 2)));
        Assert.Equal(["Two", "One", "Three"], await TitlesAsync());

        var row = Assert.Single((await client.QueryTasksAsync(new(Today, "myDay"))).Items);
        Assert.Equal(("Two", tasks[1].Etag), (row.Title, row.Etag));
        Assert.Equal(HttpStatusCode.NotFound, await ArrangeAsync((Guid.CreateVersion7(), 1), (client.Calendar.Id, 1)));
        Assert.Equal(HttpStatusCode.BadRequest, await ArrangeAsync());

        async Task<string[]> TitlesAsync() => [.. (await client.QueryTasksAsync(new(Today))).Items.Select(task => task.Title)];

        async Task<HttpStatusCode> ArrangeAsync(params (Guid Id, double SortOrder)[] places)
        {
            using var response = await client.SendAsync("POST", "tasks/actions/arrange", new([.. places.Select(place => new TaskPlacement(place.Id, place.SortOrder))]), Contract.TaskArrangeRequest);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task A_task_that_repeats_shows_its_next_occurrence_and_remembers_what_was_done()
    {
        using var client = await OpenAsync(server);
        var created = await client.CreateTaskAsync(new("Water the plants", Due: Day(2027, 1, 4), Recurrence: new(new("weekly", DaysOfWeek: ["monday"]), Count: 3)));
        var id = created.Summary.TaskId;
        Assert.Equal((true, "20270104", new DateOnly(2027, 1, 4)), (created.Summary.IsRecurring, created.Summary.OccurrenceKey, created.Summary.Due!.Date));

        var next = await CompleteAsync(client, id, "20270104");
        Assert.Equal((false, "20270111", new DateOnly(2027, 1, 11)), (next.Summary.IsCompleted, next.Summary.OccurrenceKey, next.Summary.Due!.Date));

        // The same click again does not reach the next one.
        Assert.Equal("20270111", (await CompleteAsync(client, id, "20270104")).Summary.OccurrenceKey);
        var done = Assert.Single((await client.QueryTasksAsync(new(Today, Status: "completed"))).Items);
        Assert.Equal((id, "20270104", true), (done.TaskId, done.OccurrenceKey, done.IsCompleted));

        Assert.Equal("20270104", (await CompleteAsync(client, id, "20270104", "reopen")).Summary.OccurrenceKey);
        foreach (var key in new[] { "20270104", "20270111", "20270118" })
        {
            next = await CompleteAsync(client, id, key);
        }

        Assert.True(next.Summary.IsCompleted);
        Assert.Empty((await client.QueryTasksAsync(new(Today))).Items);
        await client.DeleteAsync($"tasks/{id}");
        Assert.Empty((await client.QueryTasksAsync(new(Today, Status: "any"))).Items);
    }

    [Fact]
    public async Task A_task_moves_between_lists_with_its_day()
    {
        using var client = await OpenAsync(server);
        var list = await client.SendAsync("POST", "calendars", new(Guid.CreateVersion7(), client.Calendar.AccountId, "Errands", HoldsEvents: false), Contract.CalendarCreateRequest, Contract.CalendarSummary);
        Assert.Equal((false, true), (list.HoldsEvents, list.HoldsTasks));
        var task = (await client.CreateTaskAsync(new("Wanderer", MyDay: Today))).Summary;
        using (var moved = await client.SendAsync("POST", $"tasks/{task.TaskId}/actions/move-task", new(list.Id), Contract.ItemMoveRequest))
        {
            Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var row = Assert.Single((await client.QueryTasksAsync(new(Today, "myDay"))).Items);
        Assert.Equal((task.TaskId, list.Id), (row.TaskId, row.CalendarId));

        // An event does not fit into a list of tasks.
        var made = await client.CreateEventAsync(new(Day(2027, 1, 5), Day(2027, 1, 6), "Event"));
        using var refused = await client.SendAsync("POST", $"events/{made.Summary.EventId}/actions/move-event", new(list.Id), Contract.ItemMoveRequest);
        await refused.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
    }

    [Fact]
    public async Task Impossible_tasks_are_refused_with_the_field()
    {
        using var client = await OpenAsync(server);
        foreach (var (draft, pointer) in new (TaskDraft, string)[]
        {
            (new("A", Start: Day(2027, 1, 9), Due: Day(2027, 1, 8)), "/task/due"), (new("A", Recurrence: new(new("daily"))), "/task/recurrence"),
            (new("A", Reminders: [new(MinutesBefore: 5)]), "/task/reminders"), (new("A", Due: Day(2027, 1, 5), Recurrence: new(new("weekly", DaysOfWeek: ["someday"]))), "/task/recurrence/pattern/daysOfWeek/0"),
            (new("A", Due: new("zoned", "2027-01-05T09:00:00", "Mars/Base")), "/task/due/zone"), (new("A", Due: Day(2027, 1, 5), Recurrence: new(new("weekly", DaysOfWeek: ["monday"]))), "/task/recurrence")
        })
        {
            using var refused = await client.SendAsync("POST", "tasks", new(Guid.CreateVersion7(), client.Calendar.Id, draft), Contract.TaskCreateRequest);
            Assert.Equal([pointer], (await refused.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }
    }

    private static Task<TaskDetail> CompleteAsync(GroupwareClient client, Guid id, string? key, string action = "complete") =>
        client.SendAsync("POST", $"tasks/{id}/actions/{action}", new(key), Contract.TaskCompleteRequest, Contract.TaskDetail);
}
