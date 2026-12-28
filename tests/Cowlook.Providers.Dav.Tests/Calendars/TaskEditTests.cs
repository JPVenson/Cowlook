using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

public sealed class TaskEditTests
{
    private static readonly string Task = Samples.Calendar("BEGIN:VTODO", "UID:t", "DTSTAMP:20260101T000000Z", "SUMMARY:Tax", "X-APPLE-SORT-ORDER:7",
        "RELATED-TO:parent", "DUE;VALUE=DATE:20270131", "END:VTODO");

    private static readonly string Weekly = Samples.Calendar("BEGIN:VTODO", "UID:w", "DTSTAMP:20260101T000000Z", "SUMMARY:Bins",
        "DTSTART;TZID=Europe/Berlin:20270322T180000", "DUE;TZID=Europe/Berlin:20270322T200000", "RRULE:FREQ=WEEKLY;COUNT=3", "END:VTODO");

    [Fact]
    public void Completing_a_task_and_taking_it_back_leaves_no_trace()
    {
        var done = Update(Task, new() { Status = TaskProgress.Completed });
        Assert.Equal(["+STATUS:COMPLETED", "+PERCENT-COMPLETE:100", "+COMPLETED:20270102T030405Z"], TextDifference.Between(Task, done));
        Assert.Same(done, Update(done, new() { Status = TaskProgress.Completed }));
        Assert.Equal(["+STATUS:NEEDS-ACTION"], TextDifference.Between(Task, Update(done, new() { Status = TaskProgress.NotStarted })));
        Assert.Equal(["+STATUS:IN-PROCESS", "+PERCENT-COMPLETE:30"],
            TextDifference.Between(Task, Update(done, new() { Status = TaskProgress.InProgress, PercentComplete = 30 })));
    }

    [Fact]
    public void Fields_change_their_own_lines()
    {
        Assert.Equal(["-SUMMARY:Tax", "+SUMMARY:Tax 2026", "-DUE;VALUE=DATE:20270131", "+DESCRIPTION:Ask Ann", "+PRIORITY:1"],
            TextDifference.Between(Task, Update(Task, new() { Title = "Tax 2026", Description = "Ask Ann", Priority = 1, Due = new(null) })));
        Assert.Equal(["-DUE;VALUE=DATE:20270131", "+DUE;VALUE=DATE:20270201", "+DTSTART;VALUE=DATE:20270201"],
            TextDifference.Between(Task, Update(Task, new() { Start = Samples.Day(2027, 2, 1), Due = Samples.Day(2027, 2, 1) })));
        Assert.Same(Task, Update(Task, new() { Title = "Tax", Due = Samples.Day(2027, 1, 31), Priority = 0 }));
    }

    [Fact]
    public void A_task_without_any_date_has_reminders_at_a_fixed_time()
    {
        var bare = Samples.Calendar("BEGIN:VTODO", "UID:b", "DTSTAMP:20260101T000000Z", "SUMMARY:Call", "END:VTODO");
        var changed = Update(bare, new() { Reminders = [new(null, Duration.Zero, At: Samples.Now)] });
        Assert.Contains("TRIGGER;VALUE=DATE-TIME:20270102T030405Z\r\n", changed, StringComparison.Ordinal);
        Assert.Equal(Samples.Now, Assert.Single(Samples.Parse(changed).Tasks.Single().Reminders).At);
    }

    [Fact]
    public void A_reminder_of_a_task_without_a_start_counts_from_its_due_time() =>
        Assert.Contains("TRIGGER;RELATED=END:-P1D\r\n",
            Update(Task, new() { Reminders = [new(null, Duration.FromDays(-1))] }), StringComparison.Ordinal);

    [Fact]
    public void A_task_cannot_be_due_before_it_starts_or_recur_without_a_time()
    {
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(Task, new() { Start = Samples.Day(2027, 2, 1) }));
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(Task, new() { Start = Samples.In("Europe/Berlin", "2027-01-01T09:00") }));
        AssertProblem(CalendarEditProblem.InvalidTimes, () => Update(Task, new()
        {
            Due = new(null),
            Recurrence = new(new(new(RecurrencePatternType.Daily, 1), RecurrenceRange.Never))
        }));
    }

    [Fact]
    public void One_occurrence_of_a_recurring_task_can_be_done()
    {
        var edited = Samples.Editor.UpdateTaskOccurrence(Weekly, "20270329T160000Z", new() { Status = TaskProgress.Completed }, Samples.Context);
        var occurrences = Samples.Occurrences.Build(Samples.Parse(edited), Samples.Window(2027, 2028), ExpansionLimits.Default).Items;
        Assert.Equal(["2027-03-22T20:00+01:00 False", "2027-03-29T20:00+02:00 True", "2027-04-05T20:00+02:00 False"],
            occurrences.Select(item => $"{Samples.Format(item.End)} {((CalendarTask)item.Item).IsCompleted}"));
        var shorter = Samples.Editor.TruncateSeries(edited, "20270329T160000Z", Samples.Context)!;
        Assert.Equal(["-RRULE:FREQ=WEEKLY;COUNT=3", "+RRULE:FREQ=WEEKLY;COUNT=1"], TextDifference.Between(Weekly, shorter));
    }

    [Fact]
    public void A_new_task_can_be_read_back()
    {
        var text = Samples.Editor.CreateTask(new()
        {
            Uid = "new",
            Title = "Water the plants",
            Description = "All of them",
            Due = Samples.In("Europe/Berlin", "2027-01-08T18:00"),
            Priority = 5,
            PercentComplete = 10,
            Status = TaskProgress.InProgress,
            Categories = ["Home"],
            Reminders = [new(null, Duration.FromHours(-1))],
            Recurrence = new(new(RecurrencePatternType.Weekly, 1) { DaysOfWeek = [IsoDayOfWeek.Friday] }, new(null, 4))
        }, Samples.Context);
        var task = Samples.Parse(text).Tasks.Single();
        Assert.Equal(("Water the plants", "All of them", 5, 10, TaskProgress.InProgress), (task.Title, task.Description, task.Priority, task.PercentComplete, task.Status));
        Assert.Equal("2027-01-08T18:00+01:00", Samples.Format(task.Due!));
        Assert.Null(task.Start);
        Assert.Equal((ReminderAnchor.End, 4), (task.Reminders[0].Anchor, task.Recurrence!.Range!.Count));
        Assert.Empty(Samples.Parse(Samples.Editor.CreateTask(new() { Uid = "bare" }, Samples.Context)).Tasks.Single().Title);
    }

    private static string Update(string text, TaskPatch patch) => Samples.Editor.UpdateTask(text, patch, ExceptionHandling.Fail, Samples.Context);

    private static void AssertProblem(CalendarEditProblem expected, Action edit) => Assert.Equal(expected, Assert.Throws<CalendarEditException>(edit).Problem);
}
