using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav;
using Cowlook.Providers.Graph;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using Xunit;

namespace Cowlook.Tests;

/// <summary>Tasks of Microsoft To Do as calendar text and back (architecture/13, 0).</summary>
public sealed class GraphTaskTests
{
    private static readonly ServiceProvider Services = new ServiceCollection().AddCowlookDav([]).BuildServiceProvider();
    private static readonly ICalendarObjectParser Parser = Services.GetRequiredService<ICalendarObjectParser>();
    private readonly TaskReader _reader = new(Services.GetRequiredService<ITimeZoneCatalog>());

    /// <summary>From https://learn.microsoft.com/en-us/graph/api/todotasklist-list-tasks, with the members of the resource that the example leaves out.</summary>
    private const string Example = """
        {
          "@odata.etag": "W/\"xzyPKP0BiUGgld+lMKXwbQAAgdhkVw==\"", "importance": "low", "isReminderOn": true, "status": "inProgress", "title": "Linked entity new task 1",
          "createdDateTime": "2020-07-08T11:15:19.9359889Z", "lastModifiedDateTime": "2020-07-08T11:15:20.0614375Z", "categories": [ "Important", "Urgent; now" ], "id": "AQMkADAwATM0MDAAMS0yMDkyLWVjMzYtMDACLTAwCgBGAAAD",
          "body": { "content": "First line\r\nSecond, line", "contentType": "text" }, "dueDateTime": { "dateTime": "2020-07-10T00:00:00.0000000", "timeZone": "UTC" },
          "reminderDateTime": { "dateTime": "2020-07-09T07:30:00.0000000", "timeZone": "UTC" },
          "checklistItems": [ { "displayName": "One", "createdDateTime": "2020-07-08T11:15:19Z", "isChecked": true, "id": "1" }, { "displayName": "Two\nlines", "isChecked": false, "id": "2" }, { "displayName": " ", "id": "3" } ],
          "linkedResources": [ { "applicationName": "Partner App Name", "id": "30911960-7321-4cba-9ba0-cdb68e2984c7" } ]
        }
        """;

    [Fact]
    public void The_example_of_the_documentation_is_understood()
    {
        var task = Read(Json(Example));
        Assert.Equal(("Linked entity new task 1", TaskProgress.InProgress, 9, "2020-07-10"), (task.Title, task.Status, task.Priority, $"{task.Due!.Date:uuuu-MM-dd}"));
        Assert.Equal("First line\nSecond, line\n\n- [x] One\n- [ ] Two lines", task.Description);
        Assert.Equal(["Important", "Urgent; now"], task.Categories);
        Assert.Equal((Instant.FromUtc(2020, 7, 9, 7, 30), TimeKind.Date, null), (Assert.Single(task.Reminders).At, task.Due.Kind, task.Start));
        Assert.Empty(TaskWriter.Compare(task, task));
    }

    [Theory]
    [InlineData("2026-12-30T00:00:00.0000000")]
    [InlineData("2026-12-29T23:00:00.0000000")]
    [InlineData("2026-12-29T13:00:00.0000000")]
    [InlineData("2026-12-30T08:00:00.0000000")]
    public void A_day_is_the_same_wherever_the_program_was_that_wrote_midnight(string time) =>
        Assert.Equal(new LocalDate(2026, 12, 30), Read(new() { ["id"] = "1", ["dueDateTime"] = new JsonObject { ["dateTime"] = time, ["timeZone"] = "UTC" } }).Due!.Date);

    [Fact]
    public void What_is_done_does_not_repeat_and_nothing_begins_after_its_end()
    {
        var item = Json(Example);
        item["recurrence"] = Json("""{ "pattern": { "type": "daily", "interval": 2 }, "range": { "type": "noEnd", "startDate": "2020-07-10" } }""");
        item["startDateTime"] = new JsonObject { ["dateTime"] = "2020-07-11T00:00:00", ["timeZone"] = "UTC" };
        var open = Read(item);
        Assert.Equal((null, 2), (open.Start, open.Recurrence!.Pattern!.Interval));
        (item["status"], item["completedDateTime"]) = ("completed", new JsonObject { ["dateTime"] = "2020-07-09T10:00:00", ["timeZone"] = "W. Europe Standard Time" });
        var done = Read(item);
        Assert.Equal((null, true, Instant.FromUtc(2020, 7, 9, 8, 0)), (done.Recurrence, done.IsCompleted, done.CompletedAt));
    }

    [Fact]
    public void Only_what_differs_is_sent_and_a_repetition_follows_its_day()
    {
        var item = Json(Example);
        item["recurrence"] = Json("""{ "pattern": { "type": "weekly", "interval": 1, "daysOfWeek": [ "friday" ], "firstDayOfWeek": "monday" }, "range": { "type": "noEnd", "startDate": "2020-07-10" } }""");
        var before = Read(item);
        var moved = TaskWriter.Compare(before, before with { Due = EventTime.AllDay(new(2020, 7, 17)) });
        Assert.Equal(["dueDateTime", "recurrence"], moved.Select(member => member.Key));
        Assert.Equal(("2020-07-17T00:00:00", "2020-07-17"), ((string?)moved["dueDateTime"]!["dateTime"], (string?)moved["recurrence"]!["range"]!["startDate"]));

        // Steps are entries of their own. A date that goes takes the repetition along.
        Assert.Empty(TaskWriter.Compare(before, before with { Description = "First line\nSecond, line\n\n- [x] Another" }));
        var cleared = TaskWriter.Compare(before, before with { Due = null, Recurrence = null, Reminders = [], Priority = 0 });
        Assert.Equal(["dueDateTime", "importance", "isReminderOn", "reminderDateTime", "recurrence"], cleared.Select(member => member.Key));
        Assert.Equal((null, "normal", null), (cleared["dueDateTime"], (string?)cleared["importance"], cleared["recurrence"]));

        // Another list says when to remind by the distance from the day.
        var written = TaskWriter.Write(before with { Reminders = [new("a", ReminderAction.Display, ReminderAnchor.End, Duration.FromHours(-15), null)] });
        Assert.Equal("2020-07-09T09:00:00", (string?)written["reminderDateTime"]!["dateTime"]);
    }

    private CalendarTask Read(JsonObject item) => Assert.IsType<CalendarTask>(Parser.Parse(_reader.Read(item), ParseLimits.Stored).Main);

    private static JsonObject Json(string text) => (JsonObject)JsonNode.Parse(text)!;
}
