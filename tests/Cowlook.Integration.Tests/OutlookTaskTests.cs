using System.Text.Json.Nodes;
using Cowlook.Contracts;
using Xunit;
using static Cowlook.Integration.Tests.GroupwareClient;

namespace Cowlook.Integration.Tests;

/// <summary>The lists of Microsoft To Do beside those of the own mailbox (architecture/13, 0), against a stand-in that follows its documentation.</summary>
public sealed class OutlookTaskTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private static readonly DateOnly Today = new(2026, 12, 30);
    private readonly string _other = $"{Guid.NewGuid():N}@example.test";

    [Fact]
    public async Task Tasks_come_with_their_steps_and_change_in_part()
    {
        server.Graph.AddTask(_other, new() { ["title"] = "Paint the fence", ["importance"] = "high", ["body"] = Text("White, not grey"), ["dueDateTime"] = OnDay("2027-01-08"), ["status"] = "waitingOnOthers" }, ("Buy paint", true), ("Find a brush", false));
        server.Graph.AddTask(_other, new() { ["title"] = "Second" });
        server.Graph.AddTask(_other, new() { ["title"] = "Third" });
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var list = await ReadListAsync(client, account);
        Assert.Equal(("Tasks", true, false, true, 3), (list.Name, list.CanWrite, list.CanManage, list.IsRolling, list.OpenCount));

        var fence = await FindAsync(client, list, "Paint the fence");
        Assert.Equal(("high", new DateOnly(2027, 1, 8), "White, not grey", "notStarted"), (fence.Summary.Importance, fence.Summary.Due!.Date!.Value, fence.Notes, fence.Summary.Status));
        Assert.Equal([new("Buy paint", true), new("Find a brush")], fence.Steps);

        // Only what is different is sent, so what cowlook does not know stays as it was.
        var changed = await client.ChangeTaskAsync(fence.Summary.TaskId, new(Title: "Paint it"));
        Assert.Equal(["PATCH todo/lists/tasks title"], account.TakeChanges());
        Assert.Equal("waitingOnOthers", (string?)server.Graph.FindTasks(_other, "Paint it").Single()["status"]);
        changed = await client.ChangeTaskAsync(fence.Summary.TaskId, new(Steps: [new("Find a brush", true)]));
        Assert.Equal([new("Find a brush", true)], changed.Steps);
        Assert.Equal(["PATCH todo/lists/tasks/checklistItems displayName,isChecked", "DELETE todo/lists/tasks/checklistItems"], account.TakeChanges());
        changed = await client.ChangeTaskAsync(fence.Summary.TaskId, new(Steps: [new("Find a brush", true), new("Paint"), new("Wait")], Notes: "", Clear: ["due"]));
        Assert.Equal((3, null, null), (changed.Steps.Count, changed.Notes, changed.Summary.Due));
        Assert.Equal(["POST todo/lists/tasks/checklistItems displayName,isChecked", "POST todo/lists/tasks/checklistItems displayName,isChecked", "PATCH todo/lists/tasks body,dueDateTime"], account.TakeChanges());

        // A phone ticks a step, and somebody deletes a task there.
        server.Graph.FindTasks(_other, "Paint it").Single()["checklistItems"]![1]!["isChecked"] = true;
        server.Graph.FindTasks(_other, "Paint it").Single()["@odata.etag"] = "W/\"phone\"";
        await client.DeleteAsync($"tasks/{(await FindAsync(client, list, "Second")).Summary.TaskId}");
        await account.SynchronizeAsync();
        Assert.Equal(2, (await FindAsync(client, list, "Paint it")).Summary.CompletedStepCount);
        Assert.Equal(["Paint it", "Third"], await TitlesAsync(client, list));
    }

    [Fact]
    public async Task A_repeating_task_is_one_at_a_time()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var list = await ReadListAsync(client, account);
        var request = new TaskCreateRequest(Guid.CreateVersion7(), list.CalendarId, new("Water the plants", Steps: [new("Kitchen")], Due: Day(2027, 1, 4), Importance: "low",
            Recurrence: new(new("weekly", DaysOfWeek: ["monday"])), Reminders: [new(At: new(2027, 1, 4, 7, 30, 0, TimeSpan.Zero))]));
        var made = await client.SendAsync("POST", "tasks", request, Contract.TaskCreateRequest, Contract.TaskDetail);
        Assert.Equal((true, "low", 1, new DateTimeOffset(2027, 1, 4, 7, 30, 0, TimeSpan.Zero)), (made.Summary.IsRecurring, made.Summary.Importance, made.Steps.Count, made.Reminders.Single().At));
        var stored = server.Graph.FindTasks(_other, "Water the plants").Single();
        Assert.Equal(("weekly", "2027-01-04", "2027-01-04T00:00:00"), ((string?)stored["recurrence"]!["pattern"]!["type"], (string?)stored["recurrence"]!["range"]!["startDate"], (string?)stored["dueDateTime"]!["dateTime"]));

        // Sent once more after a lost answer, it is still one task.
        await client.SendAsync("POST", "tasks", request, Contract.TaskCreateRequest, Contract.TaskDetail);
        Assert.Single(server.Graph.FindTasks(_other, "Water the plants"));

        var row = (await client.QueryTasksAsync(new(Today, CalendarIds: [list.CalendarId]))).Items.Single();
        account.TakeChanges();
        var done = await client.SendAsync("POST", $"tasks/{row.TaskId}/actions/complete", new(row.OccurrenceKey), Contract.TaskCompleteRequest, Contract.TaskDetail);
        Assert.Equal((true, false), (done.Summary.IsCompleted, done.Summary.IsRecurring));
        Assert.Equal(["PATCH todo/lists/tasks status"], account.TakeChanges());

        // The service has made the next one.
        await account.SynchronizeAsync();
        var next = (await client.QueryTasksAsync(new(Today, CalendarIds: [list.CalendarId]))).Items.Single();
        Assert.Equal((new DateOnly(2027, 1, 11), true, 1), (next.Due!.Date!.Value, next.IsRecurring, next.StepCount));
    }

    [Fact]
    public async Task Lists_are_made_renamed_and_deleted_there_and_flagged_mail_is_no_list()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        Assert.Equal(["Calendar", "Tasks"], (await account.ReadCalendarsAsync()).Select(calendar => calendar.Name).Order());
        var made = await client.SendAsync("POST", "calendars", new(Guid.CreateVersion7(), account.Scope.AccountId.Value, "Shopping", HoldsEvents: false), Contract.CalendarCreateRequest, Contract.CalendarSummary);
        Assert.Equal((false, true, true), (made.HoldsEvents, made.HoldsTasks, made.CanManage));
        await client.SendAsync("PATCH", $"calendars/{made.Id}", new(Name: "Groceries"), Contract.CalendarChangeRequest, Contract.CalendarSummary);
        await account.SynchronizeAsync();
        await client.DeleteAsync($"calendars/{made.Id}");
        Assert.Equal(["POST todo/lists displayName", "PATCH todo/lists displayName", "DELETE todo/lists"], account.TakeChanges());
    }

    [Fact]
    public async Task A_task_of_the_own_mailbox_moves_there_with_everything()
    {
        using var client = await OpenAsync(server);
        var account = await OutlookAccount.LinkAsync(server, client, _other);
        var list = await ReadListAsync(client, account);
        var task = await client.CreateTaskAsync(new("Bake", "With nuts", [new("Flour", true), new("Eggs")], Due: Day(2027, 1, 9), Importance: "high"));
        using var moved = await client.SendAsync("POST", $"tasks/{task.Summary.TaskId}/actions/move-task", new(list.CalendarId, Guid.CreateVersion7()), Contract.ItemMoveRequest);
        Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var there = await FindAsync(client, list, "Bake");
        Assert.Equal(("With nuts", 2, 1, "high"), (there.Notes, there.Summary.StepCount, there.Summary.CompletedStepCount, there.Summary.Importance));
        Assert.Equal(2, ((JsonArray)server.Graph.FindTasks(_other, "Bake").Single()["checklistItems"]!).Count);
        Assert.Null(await client.ReadRawAsync(task.Summary.TaskId));
    }

    private static JsonObject Text(string content) => new() { ["contentType"] = "text", ["content"] = content };

    private static JsonObject OnDay(string day) => new() { ["dateTime"] = $"{day}T00:00:00.0000000", ["timeZone"] = "UTC" };

    private static async Task<TaskListSummary> ReadListAsync(GroupwareClient client, OutlookAccount account)
    {
        await account.ReadCalendarsAsync();
        return (await client.GetAsync($"task-lists?today={Today:yyyy-MM-dd}", Contract.TaskListResponse)).Items.Single(list => list.AccountId == account.Scope.AccountId.Value);
    }

    private static async Task<string[]> TitlesAsync(GroupwareClient client, TaskListSummary list) => [.. (await client.QueryTasksAsync(new(Today, CalendarIds: [list.CalendarId]))).Items.Select(task => task.Title).Order()];

    private static async Task<TaskDetail> FindAsync(GroupwareClient client, TaskListSummary list, string title)
    {
        var row = (await client.QueryTasksAsync(new(Today, CalendarIds: [list.CalendarId]))).Items.Single(task => task.Title == title);
        return await client.GetAsync($"tasks/{row.TaskId}", Contract.TaskDetail);
    }
}
