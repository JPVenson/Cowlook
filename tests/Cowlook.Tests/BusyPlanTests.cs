using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class BusyPlanTests
{
    // A Tuesday.
    private static readonly DateOnly Day = new(2026, 12, 29);

    [Fact]
    public void Only_what_overlaps_counts_and_strangers_are_unknown()
    {
        var plan = new BusyPlan([Person("ann", ("10:00", "11:00")), new("ben@example.org", IsKnown: false, [])], Day);
        Assert.True(plan.IsBusy("ANN@example.test", At("10:30"), At("11:30")));
        Assert.False(plan.IsBusy("ann@example.test", At("11:00"), At("12:00")));
        Assert.False(plan.IsBusy("ann@example.test", At("09:00"), At("10:00")));
        Assert.Null(plan.PeriodsOf("ben@example.org"));
        Assert.Null(plan.PeriodsOf("somebody@else.test"));
        Assert.False(plan.IsBusy("ben@example.org", At("10:00"), At("11:00")));
    }

    [Fact]
    public void The_event_itself_is_no_reason_against_its_time()
    {
        var plan = new BusyPlan([Person("ann", ("10:00", "11:00")), Person("cat", ("10:00", "11:00"), ("10:00", "11:00"))], Day, (At("10:00"), At("11:00")));
        Assert.False(plan.IsBusy("ann@example.test", At("10:00"), At("11:00")));
        Assert.True(plan.IsBusy("cat@example.test", At("10:00"), At("11:00")));
    }

    [Theory]
    [InlineData("08:00", 60, "29 11:30")] // Between two people who are busy one after the other there is no gap.
    [InlineData("08:00", 30, "29 08:00")]
    [InlineData("11:45", 60, "29 12:00")]
    [InlineData("16:30", 60, "30 08:00")] // Not beyond the working day.
    [InlineData("08:00", 600, null)]
    public void The_next_time_is_within_working_hours_and_suits_everybody(string from, int minutes, string? expected)
    {
        var plan = new BusyPlan([Person("ann", ("08:30", "10:00")), Person("cat", ("09:45", "11:20")), new("ben@example.org", IsKnown: false, [])], Day.AddDays(1));
        Assert.Equal(expected, plan.FindFree(At(from), TimeSpan.FromMinutes(minutes), CalendarPreferences.Default)?.ToString("dd HH:mm", null));
    }

    [Fact]
    public void Days_without_work_are_left_out_and_what_is_not_known_is_not_proposed()
    {
        // Thursday is taken, Friday is no working day here, and Monday is beyond what the server was asked for.
        var preferences = CalendarPreferences.Default with { WorkDays = [DayOfWeek.Monday, DayOfWeek.Thursday] };
        var plan = new BusyPlan([new("ann@example.test", true, [new("2026-12-31T00:00:00", "2027-01-01T00:00:00")])], new(2027, 1, 3));
        Assert.Null(plan.FindFree(At("08:00"), TimeSpan.FromHours(1), preferences));
        plan = new BusyPlan([new("ann@example.test", true, [new("2026-12-31T00:00:00", "2027-01-01T00:00:00")])], new(2027, 1, 4));
        Assert.Equal(new DateTime(2027, 1, 4, 8, 0, 0), plan.FindFree(At("08:00"), TimeSpan.FromHours(1), preferences));
    }

    [Fact]
    public void Each_day_can_have_hours_of_its_own()
    {
        var preferences = CalendarPreferences.From(new("auto", ["tuesday", "wednesday"], new("08:00", "17:00"), 30, 15, false, false, HoursByDay: [new("tuesday", "12:00", "13:00"), new("wednesday", "10:30", "18:00")]), null);
        var plan = new BusyPlan([Person("ann", ("12:00", "13:00"))], new(2026, 12, 31));
        Assert.Equal(new DateTime(2026, 12, 30, 10, 30, 0), plan.FindFree(At("08:00"), TimeSpan.FromHours(1), preferences));
        Assert.Equal((new TimeOnly(8, 0), new TimeOnly(17, 0)), preferences.HoursOn(DayOfWeek.Friday));
    }

    private static DateTime At(string time) => Day.ToDateTime(TimeOnly.Parse(time, null));

    private static PersonBusyTimes Person(string name, params (string Start, string End)[] periods) =>
        new($"{name}@example.test", IsKnown: true, [.. periods.Select(period => new BusyPeriod($"2026-12-29T{period.Start}:00", $"2026-12-29T{period.End}:00"))]);
}
