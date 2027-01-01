using Cowlook.Client.Core.Services.Calendars;
using Xunit;
using static Cowlook.Tests.CalendarSample;

namespace Cowlook.Tests;

/// <summary>Where events are drawn: days, columns, lanes (specs/ui-05, sections 4 to 6).</summary>
public sealed class CalendarLayoutTests
{
    private static readonly DayOfWeek[] WorkDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    private static readonly DateOnly Monday = new(2026, 12, 14);

    [Theory]
    [InlineData(CalendarView.Day, "2026-12-30", DayOfWeek.Monday, 3, 7, "2026-12-30", 3)]
    [InlineData(CalendarView.Week, "2026-12-30", DayOfWeek.Monday, 1, 7, "2026-12-28", 7)]
    [InlineData(CalendarView.Week, "2026-12-30", DayOfWeek.Sunday, 1, 7, "2026-12-27", 7)]
    [InlineData(CalendarView.WorkWeek, "2027-01-02", DayOfWeek.Monday, 1, 7, "2026-12-28", 5)]
    [InlineData(CalendarView.Month, "2027-02-10", DayOfWeek.Monday, 1, 7, "2027-02-01", 28)]
    [InlineData(CalendarView.Month, "2027-02-10", DayOfWeek.Sunday, 1, 7, "2027-01-31", 35)]
    [InlineData(CalendarView.Month, "2027-08-31", DayOfWeek.Monday, 1, 1, "2027-07-26", 42)]
    [InlineData(CalendarView.Agenda, "2026-12-30", DayOfWeek.Monday, 1, 1, "2026-12-30", 28)]
    [InlineData(CalendarView.Week, "2026-12-30", DayOfWeek.Monday, 1, 3, "2026-12-30", 3)]
    [InlineData(CalendarView.WorkWeek, "2026-12-30", DayOfWeek.Monday, 1, 0, "2026-12-30", 1)]
    public void Every_view_shows_its_days(CalendarView view, string anchor, DayOfWeek firstDay, int dayCount, int capacity, string first, int count)
    {
        var days = CalendarDays.Of(view, DateOnly.Parse(anchor, null), firstDay, WorkDays, dayCount, capacity);
        Assert.Equal(DateOnly.Parse(first, null), days[0]);
        Assert.Equal(count, days.Count);
        Assert.Equal(days.Order(), days);
    }

    [Theory]
    [InlineData(CalendarView.Day, 3, "2027-01-03")]
    [InlineData(CalendarView.WorkWeek, 5, "2027-01-07")]
    [InlineData(CalendarView.Week, 7, "2027-01-07")]
    [InlineData(CalendarView.Week, 3, "2027-01-03")]
    [InlineData(CalendarView.Month, 35, "2027-01-31")]
    [InlineData(CalendarView.Agenda, 28, "2027-01-07")]
    public void Forward_and_back_are_opposites(CalendarView view, int shown, string expected)
    {
        var anchor = new DateOnly(2026, 12, 31);
        var next = CalendarDays.Step(view, anchor, 1, shown);
        Assert.Equal(DateOnly.Parse(expected, null), next);
        Assert.Equal(anchor, CalendarDays.Step(view, next, -1, shown));
    }

    [Theory]
    [InlineData("2026-12-28", DayOfWeek.Monday, 53)]
    [InlineData("2027-01-04", DayOfWeek.Monday, 1)]
    [InlineData("2027-01-03", DayOfWeek.Sunday, 2)]
    [InlineData("2026-12-27", DayOfWeek.Sunday, 1)]
    public void Weeks_are_counted_as_usual_for_their_first_day(string date, DayOfWeek firstDay, int expected) =>
        Assert.Equal(expected, CalendarDays.WeekNumber(DateOnly.Parse(date, null), firstDay));

    [Fact]
    public void An_event_that_is_dropped_in_another_calendar_goes_there_even_at_the_same_time()
    {
        var (item, other) = (CalendarSample.Item("2026-12-15T09:00", "2026-12-15T10:00"), Guid.NewGuid());
        Assert.True(new EventMove(item, item.Start, item.End).IsNone);
        var move = new EventMove(item, item.Start, item.End, CalendarId: other);
        Assert.Equal((false, true, false, other), (move.IsNone, move.HasSameTime, move.ChangesDay, move.Moved.Event.CalendarId));
        Assert.Equal((item.Event.CalendarId, 11), (new EventMove(item, item.Start.AddHours(2), item.End.AddHours(2)).Moved is var moved ? (moved.Event.CalendarId, moved.Start.Hour) : default));
    }

    [Theory]
    [InlineData(null, "2026-12-15T09:30", "2026-12-15T10:30")]
    [InlineData("start", "2026-12-15T09:30", "2026-12-15T10:00")]
    [InlineData("end", "2026-12-15T09:00", "2026-12-15T10:30")]
    public void Of_an_event_dragged_by_one_end_the_other_end_stays(string? edge, string start, string end)
    {
        var item = CalendarSample.Item("2026-12-15T09:00", "2026-12-15T10:00");
        var move = EventMove.Drag(item, TimeSpan.FromMinutes(30), edge, calendarId: item.Event.CalendarId);
        var expected = CalendarSample.Item(start, end);
        Assert.Equal((expected.Start, expected.End, null), (move.Start, move.End, move.CalendarId));
    }

    [Fact]
    public void An_event_that_ends_at_midnight_stays_on_its_day()
    {
        Assert.Equal(Monday, Item("2026-12-14T22:00", "2026-12-15T00:00").LastDay);
        Assert.Equal(Monday, Item("2026-12-14T00:00", "2026-12-15T00:00", isAllDay: true).LastDay);
        Assert.Equal(Monday.AddDays(1), Item("2026-12-14T22:00", "2026-12-15T00:30").LastDay);
        Assert.Equal(Monday, Item("2026-12-14T00:00", "2026-12-14T00:00").LastDay);
    }

    [Fact]
    public void Events_that_overlap_stand_side_by_side_whatever_order_they_come_in()
    {
        CalendarItem[] items =
        [
            Item("2026-12-14T09:00", "2026-12-14T12:00", "long"), Item("2026-12-14T09:00", "2026-12-14T10:00", "a"),
            Item("2026-12-14T10:00", "2026-12-14T11:00", "b"), Item("2026-12-14T11:30", "2026-12-14T12:30", "c"), Item("2026-12-14T12:30", "2026-12-14T13:00", "alone")
        ];
        var layout = DayLayout.Arrange(items, Monday, 20);
        Assert.Equal([("long", 0, 1, 2), ("a", 1, 1, 2), ("b", 1, 1, 2), ("c", 1, 1, 2), ("alone", 0, 1, 1)],
            layout.Events.OrderBy(placed => placed.Start).ThenBy(placed => placed.Column).Select(placed => (placed.Item.Event.Title, placed.Column, placed.Span, placed.ColumnCount)));
        for (var round = 0; round < 20; round++)
        {
            Random.Shared.Shuffle(items);
            Assert.Equal(layout.Events, DayLayout.Arrange(items, Monday, 20).Events);
        }
    }

    [Fact]
    public void An_event_widens_over_columns_that_are_free_beside_it()
    {
        var layout = DayLayout.Arrange([Item("2026-12-14T09:00", "2026-12-14T12:00", "long"), Item("2026-12-14T09:00", "2026-12-14T10:00", "a"),
            Item("2026-12-14T09:30", "2026-12-14T10:30", "b"), Item("2026-12-14T11:00", "2026-12-14T12:00", "wide")], Monday, 20);
        Assert.Equal((1, 2, 3), layout.Events.Where(placed => placed.Item.Event.Title == "wide").Select(placed => (placed.Column, placed.Span, placed.ColumnCount)).Single());
    }

    [Fact]
    public void Nothing_disappears_from_a_crowded_hour_without_being_counted()
    {
        CalendarItem[] items = [.. Enumerable.Range(0, 40).Select(number => Item($"2026-12-14T09:{number:00}", "2026-12-14T11:00", $"{number}"))];
        var layout = DayLayout.Arrange(items, Monday, 20);
        Assert.Equal(DayLayout.MaxColumns - 1, layout.Events.Count);
        Assert.Equal(items.Length, layout.Events.Count + layout.Hidden.Sum(hidden => hidden.Items.Count));
    }

    [Fact]
    public void Cards_never_cover_each_other()
    {
        var random = new Random(5020);
        for (var round = 0; round < 200; round++)
        {
            CalendarItem[] items = [.. Enumerable.Range(0, 25).Select(number =>
            {
                var start = Monday.ToDateTime(TimeOnly.MinValue).AddMinutes(random.Next(-120, 1439));
                return Item(start.ToString("yyyy-MM-ddTHH:mm", null), start.AddMinutes(random.Next(0, 300)).ToString("yyyy-MM-ddTHH:mm", null), $"{number}");
            })];
            var placed = DayLayout.Arrange(items, Monday, 18).Events;
            Assert.All(placed, one => Assert.All(placed.Where(other => other != one && other.Start < one.End && one.Start < other.End), other =>
                Assert.True(other.Column >= one.Column + one.Span || one.Column >= other.Column + other.Span)));
            Assert.All(placed, one => Assert.True(one.Start >= 0 && one.End <= DayLayout.MinutesPerDay && one.End - one.Start >= 18));
        }
    }

    [Fact]
    public void An_event_over_midnight_is_cut_at_both_days()
    {
        var item = Item("2026-12-14T22:00", "2026-12-15T02:00");
        Assert.False(item.IsBar);
        Assert.Equal((1320, 1440), Assert.Single(DayLayout.Arrange([item], Monday, 20).Events) is var first ? (first.Start, first.End) : default);
        Assert.Equal((0, 120), Assert.Single(DayLayout.Arrange([item], Monday.AddDays(1), 20).Events) is var second ? (second.Start, second.End) : default);
        Assert.Empty(DayLayout.Arrange([item], Monday.AddDays(2), 20).Events);
    }

    [Fact]
    public void The_days_of_a_clock_change_keep_their_24_hours()
    {
        // Berlin, 28 March 2027: 02:00 becomes 03:00. One hour of real time is two on the wall.
        var spring = new DateOnly(2027, 3, 28);
        var over = Assert.Single(DayLayout.Arrange([Item("2027-03-28T01:30", "2027-03-28T03:30")], spring, 20).Events);
        Assert.Equal((90, 210), (over.Start, over.End));

        // 31 October 2027: 03:00 becomes 02:00. The second pass can end before it begins on the wall, and nothing breaks.
        var autumn = new DateOnly(2027, 10, 31);
        var back = Item("2027-10-31T02:45", "2027-10-31T02:15");
        Assert.Equal(back.Start, back.End);
        var layout = DayLayout.Arrange([back, Item("2027-10-31T02:30", "2027-10-31T03:00")], autumn, 20);
        Assert.Equal(2, layout.Events.Count);
        Assert.All(layout.Events, placed => Assert.Equal(2, placed.ColumnCount));

        // A whole day of 23 or 25 hours is one day.
        Assert.Equal(spring, Item("2027-03-28T00:00", "2027-03-29T00:00", isAllDay: true).LastDay);
    }

    [Fact]
    public void Bars_share_lanes_and_are_cut_at_the_edges_of_the_week()
    {
        DateOnly[] week = [.. Enumerable.Range(0, 7).Select(Monday.AddDays)];
        var layout = LaneLayout.Arrange([Item("2026-12-18T00:00", "2026-12-23T00:00", "over the end", true), Item("2026-12-10T00:00", "2026-12-16T00:00", "from before", true),
            Item("2026-12-15T00:00", "2026-12-16T00:00", "one day", true), Item("2026-12-16T09:00", "2026-12-16T10:00", "timed")], week, 5);
        Assert.Equal([("from before", 0, 2, 0, true, false), ("one day", 1, 1, 1, false, false), ("timed", 2, 1, 0, false, false), ("over the end", 4, 3, 0, false, true)],
            layout.Bars.Select(bar => (bar.Item.Event.Title, bar.FirstDay, bar.DayCount, bar.Lane, bar.IsCutBefore, bar.IsCutAfter)));
        Assert.Equal(2, layout.LaneCount);
        Assert.All(layout.Hidden, count => Assert.Equal(0, count));
    }

    [Fact]
    public void Every_day_shows_or_counts_each_of_its_events()
    {
        var random = new Random(5020);
        DateOnly[] week = [.. Enumerable.Range(0, 7).Select(Monday.AddDays)];
        for (var round = 0; round < 200; round++)
        {
            CalendarItem[] items = [.. Enumerable.Range(0, 20).Select(number =>
            {
                var start = Monday.AddDays(random.Next(-2, 7));
                return Item($"{EventTimes.Print(start)}T00:00", $"{EventTimes.Print(start.AddDays(random.Next(1, 5)))}T00:00", $"{number}", true);
            })];
            var layout = LaneLayout.Arrange(items, week, 4);
            for (var day = 0; day < 7; day++)
            {
                var drawn = layout.Bars.Where(bar => bar.FirstDay <= day && day < bar.FirstDay + bar.DayCount).ToArray();
                Assert.Equal(items.Count(item => item.IsOn(week[day])), drawn.Length + layout.Hidden[day]);
                Assert.Equal(drawn.Length, drawn.Select(bar => bar.Lane).Distinct().Count());
                Assert.True(drawn.Length + (layout.Hidden[day] > 0 ? 1 : 0) <= 4);
                Assert.True(layout.Hidden[day] == 0 || drawn.All(bar => bar.Lane < 3));
            }
        }
    }

    [Fact]
    public void Colours_of_other_programs_stay_readable()
    {
        Assert.Equal("blue", Swatch.Match("#0178D3"));
        Assert.Null(Swatch.Match("#112233"));
        Assert.All(Swatch.Keys, key => Assert.Equal(key, Swatch.Match(Swatch.ColorOf(key))));
        var random = new Random(5020);
        for (var round = 0; round < 2000; round++)
        {
            (double, double, double) color = (random.Next(256), random.Next(256), random.Next(256));
            foreach (var roles in new[] { Swatch.Light(color), Swatch.Dark(color) })
            {
                Assert.True(Swatch.Contrast(roles[2], roles[0]) >= 4.4, $"{color}");
                Assert.True(Swatch.Contrast(roles[2], roles[1]) >= 4.4, $"{color}");
            }
        }
    }
}
