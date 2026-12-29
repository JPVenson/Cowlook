using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Todo;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

/// <summary>The rules of the to-do list that need neither a server nor a browser.</summary>
public sealed class TaskRulesTests
{
    // A Monday.
    private static readonly DateOnly Today = new(2026, 12, 28);
    private static readonly System.Threading.Tasks.Task Done = System.Threading.Tasks.Task.CompletedTask;
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Theory]
    [InlineData("2026-12-27", "overdue")]
    [InlineData("2026-12-28", "today")]
    [InlineData("2026-12-29", "tomorrow")]
    [InlineData("2026-12-30", "week")]
    [InlineData("2027-01-03", "week")]
    [InlineData("2027-01-04", "later")]
    public void Planned_groups_by_the_distance_from_today(string day, string group) => Assert.Equal(group, TaskDates.GroupOf(Day(day), Today));

    [Fact]
    public void Tomorrow_comes_before_the_end_of_the_week()
    {
        var sunday = Day("2027-01-03");
        Assert.Equal("tomorrow", TaskDates.GroupOf(Day("2027-01-04"), sunday));
        Assert.Equal("later", TaskDates.GroupOf(Day("2027-01-05"), sunday));
        Assert.Equal(Day("2027-01-04"), TaskDates.NextWeek(sunday));
        Assert.Equal(Day("2027-01-04"), TaskDates.NextWeek(Today));
    }

    [Fact]
    public void A_due_time_counts_on_the_day_it_has_here()
    {
        var late = new EventTime("zoned", "2026-12-28T20:00:00", "America/New_York", new DateTimeOffset(2026, 12, 29, 1, 0, 0, TimeSpan.Zero));
        Assert.Equal(Day("2026-12-29"), TaskDates.DayOf(late, Berlin));
        Assert.Equal(Today, TaskDates.DayOf(new("date", Date: Today), Berlin));
        Assert.Null(TaskDates.DayOf(null, Berlin));
    }

    [Fact]
    public void Another_day_keeps_the_time_another_program_gave_a_task()
    {
        Assert.Equal(new("date", Date: Today), TaskDates.ToDue(Today, null, null, Berlin));
        Assert.Equal(new("zoned", "2026-12-28T17:30:00", "Europe/Rome"), TaskDates.ToDue(Today, new("zoned", "2026-12-24T17:30:00", "Europe/Rome", DateTimeOffset.UnixEpoch), null, Berlin));

        // Start and due have to be of one kind.
        Assert.Equal("zoned", TaskDates.ToDue(Today, null, new("utc", Utc: new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)), Berlin).Kind);
    }

    [Fact]
    public void My_day_offers_what_is_late_due_or_new()
    {
        var now = new DateTimeOffset(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
        TaskSummary[] tasks =
        [
            Task("late", due: "2026-12-20"), Task("later still", due: "2026-12-26"), Task("today", due: "2026-12-28"), Task("next year", due: "2027-02-01") with { CreatedAt = now.AddYears(-1) },
            Task("new") with { CreatedAt = now.AddDays(-2) }, Task("old") with { CreatedAt = now.AddDays(-20) },
            Task("already there", due: "2026-12-28") with { MyDay = Today }, Task("done", due: "2026-12-28") with { IsCompleted = true, Status = "completed" }
        ];
        var chosen = TaskSuggestions.Choose([.. tasks, tasks[0]], Today, Berlin);
        Assert.Equal([("later still", "overdue"), ("late", "overdue"), ("today", "today"), ("new", "recent")], chosen.Select(suggestion => (suggestion.Task.Title, suggestion.Reason)));
    }

    [Fact]
    public void Yesterdays_choice_for_my_day_can_be_offered_again()
    {
        var task = Task("again", due: "2026-12-28") with { MyDay = Today.AddDays(-1) };
        Assert.Single(TaskSuggestions.Choose([task], Today, Berlin));
        Assert.False(TaskPlace.MyDay.Contains(task, Today));
    }

    [Fact]
    public void A_task_between_two_neighbours_gets_one_number_between_theirs()
    {
        var tasks = new[] { Task("a", order: 10), Task("b", order: 20), Task("c", order: 30) };
        var (task, order) = Assert.Single(TaskOrder.Place(tasks, tasks[2], 1));
        Assert.Same(tasks[2], task);
        Assert.InRange(order, 10.001, 19.999);
        Assert.Empty(TaskOrder.Place(tasks, tasks[1], 1));
    }

    [Fact]
    public void Numbers_are_given_to_everything_below_a_task_that_has_none()
    {
        // Tasks nobody has moved stand on top. Without numbers they would stay above the moved one.
        var tasks = new[] { Task("a"), Task("b"), Task("c"), Task("d", order: 5) };
        var places = TaskOrder.Place(tasks, tasks[0], 1);
        Assert.Equal(["a", "c"], places.Select(place => place.Task.Title));
        Assert.Equal(["b", "a", "c", "d"], Apply(tasks, places));
    }

    [Fact]
    public void Every_place_can_be_reached_from_every_other()
    {
        var random = new Random(4);
        TaskSummary[] tasks = [.. Enumerable.Range(0, 7).Select(index => Task($"{index}", order: index % 3 == 2 ? index : null))];
        tasks = [.. TaskOrder.Sort(tasks, new("order"), Berlin)];
        for (var round = 0; round < 400; round++)
        {
            var (from, to) = (random.Next(tasks.Length), random.Next(tasks.Length));
            var expected = tasks.Select(task => task.Title).ToList();
            var moved = tasks[from];
            expected.RemoveAt(from);
            expected.Insert(to, moved.Title);
            var places = TaskOrder.Place(tasks, moved, to);
            tasks = [.. TaskOrder.Sort(tasks.Select(task => places.FirstOrDefault(place => place.Task == task) is { Task: not null } place ? task with { SortOrder = place.SortOrder } : task), new("order"), Berlin)];
            Assert.Equal(expected, tasks.Select(task => task.Title));
        }
    }

    [Fact]
    public void Numbers_that_have_become_too_close_are_spread()
    {
        var tasks = new[] { Task("a", order: 1), Task("b", order: 1 + 1e-9), Task("c", order: 2) };
        var places = TaskOrder.Place(tasks, tasks[2], 1);
        Assert.Equal(["c", "b"], places.Select(place => place.Task.Title));
        Assert.Equal(["a", "c", "b"], Apply(tasks, places));
    }

    [Fact]
    public void Sorting_by_date_puts_tasks_without_one_last()
    {
        var tasks = new[] { Task("none"), Task("late", due: "2026-12-30"), Task("soon", due: "2026-12-28") };
        Assert.Equal(["soon", "late", "none"], TaskOrder.Sort(tasks, new("due"), Berlin).Select(task => task.Title));
    }

    [Fact]
    public void Two_tasks_of_the_same_second_keep_the_newer_one_on_top()
    {
        var second = new DateTimeOffset(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
        var (older, newer) = (Task("older") with { TaskId = Guid.CreateVersion7(second), CreatedAt = second }, Task("newer") with { TaskId = Guid.CreateVersion7(second.AddMilliseconds(300)), CreatedAt = second });
        Assert.Equal(["newer", "older"], TaskOrder.Sort([older, newer], new("order"), Berlin).Select(task => task.Title));
    }

    [Theory]
    [InlineData("daily", "Every day", "Jeden Tag")]
    [InlineData("weekdays", "Every working day", "Jeden Arbeitstag")]
    [InlineData("weekly", "Every week on Monday", "Jede Woche am Montag")]
    [InlineData("monthly", "Every month on day 28", "Jeden Monat am 28.")]
    [InlineData("yearly", "Every year on 28 December", "Jedes Jahr am 28. Dezember")]
    public void The_usual_repetitions_have_a_sentence(string preset, string english, string german)
    {
        var recurrence = TaskRepetition.Create(preset, Today);
        Assert.Equal(english, TaskRecurrenceText.Describe(recurrence, new("en", "en")));
        Assert.Equal(german, TaskRecurrenceText.Describe(recurrence, new("de", "en")));
        Assert.Equal(preset, TaskRepetition.PresetOf(recurrence, Today));
        Assert.Null(TaskRepetition.PresetOf(recurrence with { Count = 3 }, Today));
        Assert.True(TaskRepetition.IsOn(recurrence.Pattern!, Today));
    }

    [Fact]
    public void Unusual_repetitions_have_one_as_well()
    {
        var (english, german) = (new MailText("en", "en"), new MailText("de", "en"));
        var twoDays = new Recurrence(new("weekly", 2, ["friday", "monday", "wednesday"]), Until: new(2027, 3, 1));
        Assert.Equal("Every 2 weeks on Monday, Wednesday and Friday, until 1 March 2027", TaskRecurrenceText.Describe(twoDays, english));
        Assert.Equal("Alle 2 Wochen am Montag, Mittwoch und Freitag, bis 1. März 2027", TaskRecurrenceText.Describe(twoDays, german));
        var lastFriday = new Recurrence(new("monthlyOnWeekday", DaysOfWeek: ["friday"], Position: "last"), Count: 6);
        Assert.Equal("Every month on the last Friday, 6 times", TaskRecurrenceText.Describe(lastFriday, english));
        Assert.Equal("Jeden Monat am letzten Freitag, 6-mal", TaskRecurrenceText.Describe(lastFriday, german));
        var advent = new Recurrence(new("yearlyOnWeekday", 1, ["sunday"], Month: 12, Position: "first"));
        Assert.Equal("Every year on the first Sunday of December", TaskRecurrenceText.Describe(advent, english));
        Assert.Equal("Every 3 days, once", TaskRecurrenceText.Describe(new(new("daily", 3), Count: 1), english));
        Assert.Equal("A rule of another program", TaskRecurrenceText.Describe(new(Rule: "FREQ=HOURLY"), english));
    }

    [Theory]
    [InlineData("2026-12-28", "2026-12-28")]
    [InlineData("2026-12-29", "2027-01-04")]
    public void A_series_begins_on_a_day_of_its_pattern(string from, string first) =>
        Assert.Equal(Day(first), TaskRepetition.FirstDay(new("weekly", DaysOfWeek: ["monday"]), Day(from)));

    [Fact]
    public void The_last_and_the_first_weekday_of_a_month_are_found()
    {
        Assert.Equal(Day("2027-01-29"), TaskRepetition.FirstDay(new("monthlyOnWeekday", DaysOfWeek: ["friday"], Position: "last"), Today));
        Assert.Equal(Day("2027-01-01"), TaskRepetition.FirstDay(new("monthlyOnWeekday", DaysOfWeek: ["friday"], Position: "first"), Today));
        Assert.Equal(Day("2028-02-29"), TaskRepetition.FirstDay(new("yearlyOnDate", Month: 2, DayOfMonth: 29), Today));
    }

    [Fact]
    public void Another_due_day_takes_the_rule_along()
    {
        var task = Detail(Task("a", due: "2026-12-28") with { IsRecurring = true }, recurrence: TaskRepetition.Create("weekly", Today));
        var change = TaskChanges.SetDue(task, Day("2026-12-31"), Berlin);
        Assert.Equal((Day("2026-12-31"), "thursday"), (change.Due!.Date, Assert.Single(change.Recurrence!.Pattern!.DaysOfWeek!)));

        // With several days nobody can say which of them moves, so the task goes to the next one that fits.
        change = TaskChanges.SetDue(task with { Recurrence = TaskRepetition.Create("weekdays", Today) }, Day("2027-01-02"), Berlin);
        Assert.Equal((Day("2027-01-04"), (Recurrence?)null), (change.Due!.Date, change.Recurrence));

        change = TaskChanges.SetDue(task, null, Berlin);
        Assert.Equal(["due", "recurrence"], change.Clear);
    }

    [Fact]
    public void A_reminder_of_a_series_is_a_distance_and_of_a_single_task_a_time()
    {
        var single = Detail(Task("a", due: "2026-12-30"));
        var at = new DateTime(2026, 12, 29, 9, 0, 0);
        var change = TaskChanges.SetReminder(single, at, Berlin);
        Assert.Equal(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.FromHours(1)), Assert.Single(change.Reminders!).At);

        // The day before at nine.
        var series = Detail(Task("a", due: "2026-12-30") with { IsRecurring = true }, recurrence: TaskRepetition.Create("weekly", Day("2026-12-30")));
        Assert.Equal(900, Assert.Single(TaskChanges.SetReminder(series, at, Berlin).Reminders!).MinutesBefore);

        // Where only the next one exists, its reminder is a time, and nothing has to be turned into a distance.
        Assert.NotNull(Assert.Single(TaskChanges.SetReminder(series, at, Berlin, isRolling: true).Reminders!).At);
        Assert.Null(TaskChanges.SetRecurrence(single with { Reminders = [new("k", "display", null, false, new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero))] }, new(new("daily")), new(2026, 12, 30), Berlin, isRolling: true).Reminders);
        Assert.Equal(at, TaskReminders.TimeOf(new("k", "display", 900, false, null), series.Summary.Due, null, Berlin));

        // A single task that begins to repeat gets the distance, and one that loses its date the time.
        var reminded = single with { Reminders = [new("k", "display", null, false, change.Reminders![0].At)] };
        Assert.Equal(900, Assert.Single(TaskChanges.SetRecurrence(reminded, TaskRepetition.Create("daily", Today), Today, Berlin).Reminders!).MinutesBefore);
        reminded = series with { Reminders = [new("k", "display", 900, false, null)] };
        Assert.Equal(change.Reminders[0].At, Assert.Single(TaskChanges.SetDue(reminded, null, Berlin).Reminders!).At);
        Assert.Empty(TaskChanges.SetReminder(series, null, Berlin).Reminders!);
    }

    [Fact]
    public void The_menus_say_which_day_and_time_they_mean()
    {
        var (english, german) = (new MailText("en", "en"), new MailText("de", "en"));
        var morning = new DateTime(2026, 12, 28, 8, 20, 0);
        Assert.Equal(["Later today (12:00)", "Tomorrow (Tue, 09:00)", "Next week (Mon, 09:00)", "Choose a day and time…"], Labels(TaskChoices.Reminder(morning, false, english, _ => Done, () => Done)));
        Assert.Equal(["Morgen (Di, 09:00)", "Nächste Woche (Mo, 09:00)", "Tag und Uhrzeit wählen …", "Erinnerung entfernen"],
            Labels(TaskChoices.Reminder(morning.AddHours(13), true, german, _ => Done, () => Done)).Select(label => label.Replace(".", "", StringComparison.Ordinal)));
        Assert.Equal(["Today (Mon)", "Tomorrow (Tue)", "Next week (Mon)", "Choose a day…"], Labels(TaskChoices.Due(Today, null, english, _ => Done, () => Done)));

        static string[] Labels(IReadOnlyList<MenuItem> items) => [.. items.Select(item => item.Label)];
    }

    [Fact]
    public void A_change_goes_ahead_if_something_else_was_changed_meanwhile()
    {
        var seen = Detail(Task("a", due: "2026-12-30"), recurrence: TaskRepetition.Create("weekly", Today));
        var now = seen with { Notes = "new", Recurrence = TaskRepetition.Create("weekly", Today) };
        Assert.True(TaskEdit.FitsOn(new(Title: "b"), seen, now));
        Assert.True(TaskEdit.FitsOn(new(Clear: ["recurrence"]), seen, now));
        Assert.False(TaskEdit.FitsOn(new(Notes: "mine"), seen, now));
        Assert.False(TaskEdit.FitsOn(new(Clear: ["due"]), seen, now with { Summary = now.Summary with { Due = null } }));
    }

    [Theory]
    [InlineData("  Buy\r\n milk\t now ", "Buy milk now")]
    [InlineData("\n", "")]
    public void A_title_is_one_line(string typed, string title) => Assert.Equal(title, TaskEdit.CleanTitle(typed));

    [Fact]
    public void A_title_is_cut_without_tearing_a_character_apart()
    {
        Assert.Equal(255, TaskEdit.CleanTitle(new('x', 400)).Length);
        Assert.Equal(254, TaskEdit.CleanTitle(new string('x', 254) + "\U0001F600").Length);
    }

    [Fact]
    public void Every_text_of_tasks_and_people_exists_in_both_languages()
    {
        var resources = typeof(Client.Routes).Assembly;
        foreach (var name in new[] { "TaskResources", "ContactResources" })
        {
            var (english, german) = (Keys(name), Keys($"{name}De"));
            Assert.NotEmpty(english);
            Assert.Equal(english, german);
        }

        string[] Keys(string name)
        {
            using var set = new System.Resources.ResourceManager($"Cowlook.Client.Resources.{name}", resources).GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, false)!;
            return [.. set.Cast<System.Collections.DictionaryEntry>().Select(entry => (string)entry.Key).Order(StringComparer.Ordinal)];
        }
    }

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Apply(TaskSummary[] tasks, IReadOnlyList<(TaskSummary Task, double SortOrder)> places) =>
        [.. TaskOrder.Sort(tasks.Select(task => places.Any(place => place.Task == task) ? task with { SortOrder = places.Single(place => place.Task == task).SortOrder } : task), new("order"), Berlin).Select(task => task.Title)];

    private static int _created;

    /// <summary>The first one made is the newest, so that lists stay in the order they are written in.</summary>
    internal static TaskSummary Task(string title, string? due = null, double? order = null) => new(Guid.CreateVersion7(), null, Guid.Empty, Guid.Empty, title, "notStarted", false, null, "normal", null,
        due is null ? null : new("date", Date: Day(due)), false, false, false, 0, 0, null, order, [], null, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(-Interlocked.Increment(ref _created)), true, "1");

    internal static TaskDetail Detail(TaskSummary summary, string? notes = null, Recurrence? recurrence = null) => new(summary, notes, [], [], recurrence, null);
}
