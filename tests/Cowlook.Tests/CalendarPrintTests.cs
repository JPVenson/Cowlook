using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class CalendarPrintTests
{
    private static readonly MailText English = new("en", "en");
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DayOfWeek[] WorkDays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    [Fact]
    public void Days_with_events_are_listed_with_the_times_of_that_day()
    {
        CalendarItem[] items =
        [
            Item("Late <b>", "2026-12-15T18:00:00", "2026-12-16T10:00:00", location: "Pier & Quay"), Item("Early", "2026-12-15T09:00:00", "2026-12-15T10:00:00"),
            Item("Trip", "2026-12-15T00:00:00", "2026-12-17T00:00:00", isAllDay: true) with { Rank = 1 }, Item("Off", "2026-12-15T11:00:00", "2026-12-15T11:00:00", status: "cancelled")
        ];
        CalendarSummary[] calendars = [CalendarSample.Calendar(items[1].Event.CalendarId, "Work"), CalendarSample.Calendar(Guid.NewGuid(), "Home")];
        var html = Print(new(CalendarView.Agenda), Monday, Monday.AddDays(2), items, calendars);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("14 December", html, StringComparison.Ordinal);
        Assert.Equal(["Trip", "Early", "Off", "Late", "Trip", "Late"], Order(html, "Trip", "Early", "Off", "Late"));
        Assert.Contains("<td>18:00 –</td><td><strong>Late &lt;b&gt;</strong><small>Pier &amp; Quay</small>", html, StringComparison.Ordinal);
        Assert.Contains("<td>– 10:00</td>", html, StringComparison.Ordinal);
        Assert.Contains("<td>09:00 – 10:00</td><td><strong>Early</strong><small>Work</small>", html, StringComparison.Ordinal);
        Assert.Contains("<td>11:00</td><td><strong class=\"off\">", html, StringComparison.Ordinal);
        Assert.Contains("<p>", Print(new(CalendarView.Agenda), Monday, Monday, []), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_day_week_or_month_gets_a_sheet_of_its_own()
    {
        Assert.Equal([1, 1, 1], Divide(CalendarView.Day, Monday, Monday.AddDays(2)).Select(page => page.Days.Count));
        Assert.Equal([(Monday, 7), (Monday.AddDays(7), 7)], Divide(CalendarView.Week, Monday.AddDays(3), Monday.AddDays(7)).Select(page => (page.Days[0], page.Days.Count)));
        Assert.Equal([(Monday, 5)], Divide(CalendarView.WorkWeek, Monday.AddDays(5), Monday.AddDays(5)).Select(page => (page.Days[0], page.Days.Count)));
        Assert.Equal([new(2027, 1, 1), new(2027, 2, 1)], Divide(CalendarView.Month, new(2027, 1, 31), new(2027, 2, 1)).Select(page => page.Anchor));
        Assert.Equal(3, Assert.Single(Divide(CalendarView.Agenda, Monday, Monday.AddDays(2))).Days.Count);

        Assert.Equal(PrintPlan.MaxPages, PrintPlan.Divide(CalendarView.Day, Monday, Monday.AddDays(PrintPlan.MaxPages), DayOfWeek.Monday, WorkDays, out var isCut).Count);
        Assert.True(isCut);
        Assert.Equal(PrintPlan.MaxPages, PrintPlan.Divide(CalendarView.Day, Monday, Monday.AddDays(PrintPlan.MaxPages - 1), DayOfWeek.Monday, WorkDays, out isCut).Count);
        Assert.False(isCut);
        Assert.Equal(3, Count(Print(new(CalendarView.Day), Monday, Monday.AddDays(2), []), "<section"));
        Assert.Contains("@page{size:landscape;", Print(new(CalendarView.Week, IsLandscape: true), Monday, Monday, []), StringComparison.Ordinal);
    }

    [Fact]
    public void Working_hours_are_proposed_and_widened_for_an_event_outside_of_them()
    {
        DateOnly[] days = [Monday, Monday.AddDays(1)];
        Assert.Equal((8, 17), PrintPlan.ProposeHours(days, [], CalendarPreferences.Default));
        Assert.Equal((6, 21), PrintPlan.ProposeHours(days, [Item("Run", "2026-12-14T06:45:00", "2026-12-14T07:15:00"), Item("Talk", "2026-12-15T19:00:00", "2026-12-15T20:05:00")], CalendarPreferences.Default));
        Assert.Equal((0, 24), PrintPlan.ProposeHours(days, [Item("Night", "2026-12-14T22:00:00", "2026-12-15T05:00:00")], CalendarPreferences.Default));
        Assert.Equal((8, 17), PrintPlan.ProposeHours(days, [Item("Trip", "2026-12-14T00:00:00", "2026-12-15T00:00:00", isAllDay: true), Item("Other", "2026-12-20T05:00:00", "2026-12-20T06:00:00")], CalendarPreferences.Default));
    }

    [Fact]
    public void Events_stand_at_their_hours_side_by_side_and_those_outside_are_named_below()
    {
        CalendarItem[] items =
        [
            Item("First", "2026-12-14T10:00:00", "2026-12-14T12:00:00", location: "Pier"), Item("Second", "2026-12-14T11:00:00", "2026-12-14T13:00:00", classification: "private"),
            Item("Half", "2026-12-14T07:00:00", "2026-12-14T09:00:00"), Item("Run", "2026-12-14T05:00:00", "2026-12-14T06:00:00"), Item("Trip", "2026-12-13T00:00:00", "2026-12-16T00:00:00", isAllDay: true)
        ];
        var html = Print(new(CalendarView.Day, 8, 18), Monday, Monday, items);
        Assert.Contains("inset-block-start:20%;block-size:calc(20% - 1px);inset-inline-start:0%;inline-size:calc(50% - 1px)", html, StringComparison.Ordinal);
        Assert.Contains("inset-block-start:30%;block-size:calc(20% - 1px);inset-inline-start:50%;inline-size:calc(50% - 1px)", html, StringComparison.Ordinal);

        // The part before the first hour is missing, the time is the whole one.
        Assert.Contains("inset-block-start:0%;block-size:calc(10% - 1px)", html, StringComparison.Ordinal);
        Assert.Contains("07:00 – 09:00", html, StringComparison.Ordinal);
        Assert.Equal(1, Count(html, "<svg class=\"lock\""));
        Assert.Contains("class=\"event bar busy before after\"", html, StringComparison.Ordinal);
        Assert.Contains("<li>Mon 14, 05:00 – 06:00 <strong>Run</strong></li>", html[html.IndexOf("class=\"notes\"", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains("Pier", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Pier", Print(new(CalendarView.Day, 8, 18, ShowsPlaces: false), Monday, Monday, items), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CalendarView.Day, 9)]
    [InlineData(CalendarView.Month, 400)]
    public void Nothing_disappears_where_there_is_no_room(CalendarView view, int count)
    {
        CalendarItem[] items = [.. Enumerable.Range(0, count).Select(index => Item($"Event {index:000}.", $"2026-12-{(view == CalendarView.Day ? 14 : 1 + (index % 28)):00}T10:00:00", $"2026-12-{(view == CalendarView.Day ? 14 : 1 + (index % 28)):00}T11:00:00"))];
        var html = Print(new(view, IsLandscape: true), Monday, Monday, items);
        Assert.Contains("class=\"notes\"", html, StringComparison.Ordinal);
        Assert.Contains(" more\" style=", html, StringComparison.Ordinal);
        Assert.All(items, item => Assert.Equal(1, Count(html, item.Event.Title)));
    }

    [Fact]
    public void Colours_and_backgrounds_are_there_only_if_somebody_wants_them()
    {
        CalendarItem[] items = [Item("Early", "2026-12-14T09:00:00", "2026-12-14T10:00:00")];
        CalendarSummary[] calendars = [CalendarSample.Calendar(items[0].Event.CalendarId, "Work")];
        Assert.DoesNotContain("--cl-swatch-accent:", Print(new(CalendarView.Day), Monday, Monday, items, calendars), StringComparison.Ordinal);
        var html = Print(new(CalendarView.Day, IsColoured: true), Monday, Monday, items, calendars);
        Assert.Equal(2, Count(html, "--cl-swatch-accent:"));
        Assert.Contains("class=\"portrait colour\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_month_has_a_cell_for_each_day_and_bars_over_several_of_them()
    {
        var html = Print(new(CalendarView.Month, IsLandscape: true), Monday, Monday, [Item("Early", "2026-12-15T09:00:00", "2026-12-15T10:00:00"), Item("Trip", "2026-12-15T00:00:00", "2026-12-18T00:00:00", isAllDay: true)]);
        Assert.Equal(35, Count(html, "<div class=\"cell"));
        Assert.Contains("<div class=\"cell other\" style=\"grid-column:2\">30</div>", html, StringComparison.Ordinal);
        Assert.Contains("grid-column:3/span 3;grid-row:2\"><strong>Trip</strong>", html, StringComparison.Ordinal);
        Assert.Contains("grid-column:3/span 1;grid-row:3\">09:00 <strong>Early</strong>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Times_are_written_as_the_person_wants_them()
    {
        var job = new PrintJob(new(CalendarView.Day, 13, 15), Divide(CalendarView.Day, Monday, Monday), [], "Bob <x>", [CalendarSample.Calendar(name: "Work & more")], CalendarPreferences.Default, IsFiltered: true);
        var html = CalendarPrint.Create(new("en", "en", "12h"), job);
        Assert.Contains("%\">1:00 pm</span>", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<strong>Bob &lt;x&gt;</strong><br>Work &amp; more<br>A filter is on", html, StringComparison.Ordinal);
    }

    private static IReadOnlyList<PrintPage> Divide(CalendarView view, DateOnly from, DateOnly to) => PrintPlan.Divide(view, from, to, DayOfWeek.Monday, WorkDays, out _);

    private static string Print(PrintOptions options, DateOnly from, DateOnly to, IReadOnlyList<CalendarItem> items, params CalendarSummary[] calendars) =>
        CalendarPrint.Create(English, new(options, Divide(options.View, from, to), items, "Bob", calendars, CalendarPreferences.Default));

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private static IEnumerable<string> Order(string html, params string[] titles) =>
        titles.SelectMany(title => Enumerable.Range(0, html.Length).Where(index => string.CompareOrdinal(html, index, title, 0, title.Length) == 0).Select(index => (index, title))).Order().Select(entry => entry.title);

    private static CalendarItem Item(string title, string start, string end, bool isAllDay = false, string? location = null, string status = "confirmed", string classification = "normal") => CalendarItem.From(new(
        Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "single", title, location, new("zoned", start, "Europe/Berlin"), new("zoned", end, "Europe/Berlin"), start, end, isAllDay, "busy", classification,
        status, false, false, null, null, false, false, false, [], null, true, false, "\"1\""));
}
