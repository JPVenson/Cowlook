using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class CalendarPrintTests
{
    private static readonly MailText English = new("en", "en");

    [Fact]
    public void Days_with_events_are_listed_with_the_times_of_that_day()
    {
        CalendarItem[] items =
        [
            Item("Late <b>", "2026-12-15T18:00:00", "2026-12-16T10:00:00", location: "Pier & Quay"), Item("Early", "2026-12-15T09:00:00", "2026-12-15T10:00:00"),
            Item("Trip", "2026-12-15T00:00:00", "2026-12-17T00:00:00", isAllDay: true) with { Rank = 1 }, Item("Off", "2026-12-15T11:00:00", "2026-12-15T11:00:00", status: "cancelled")
        ];
        var html = CalendarPrint.Create(English, [new(2026, 12, 14), new(2026, 12, 15), new(2026, 12, 16)], items, null, item => item.Event.Title == "Early" ? "Work" : null);
        Assert.DoesNotContain("<b>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("14 December", html, StringComparison.Ordinal);
        Assert.Equal(["Trip", "Early", "Off", "Late", "Trip", "Late"], Order(html, "Trip", "Early", "Off", "Late"));
        Assert.Contains("<td>18:00 –</td><td><strong>Late &lt;b&gt;</strong><small>Pier &amp; Quay</small>", html, StringComparison.Ordinal);
        Assert.Contains("<td>– 10:00</td>", html, StringComparison.Ordinal);
        Assert.Contains("<td>09:00 – 10:00</td><td><strong>Early</strong><small>Work</small>", html, StringComparison.Ordinal);
        Assert.Contains("<td>11:00</td><td><strong class=\"off\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_month_is_a_table_and_an_empty_time_says_so()
    {
        DateOnly[] days = [.. Enumerable.Range(0, 35).Select(new DateOnly(2026, 11, 30).AddDays)];
        var html = CalendarPrint.Create(English, days, [Item("Early", "2026-12-15T09:00:00", "2026-12-15T10:00:00")], 12, _ => null);
        Assert.Equal((6, 7, 35), (Count(html, "<tr>"), Count(html, "<th>"), Count(html, "<td")));
        Assert.Contains("<td>15<p>09:00 <strong>Early</strong></p></td>", html, StringComparison.Ordinal);
        Assert.Contains("<td class=\"other\">30</td>", html, StringComparison.Ordinal);
        Assert.Contains("<p>", CalendarPrint.Create(English, days, [], null, _ => null), StringComparison.Ordinal);
    }

    private static int Count(string text, string part) => text.Split(part).Length - 1;

    private static IEnumerable<string> Order(string html, params string[] titles) =>
        titles.SelectMany(title => Enumerable.Range(0, html.Length).Where(index => string.CompareOrdinal(html, index, title, 0, title.Length) == 0).Select(index => (index, title))).Order().Select(entry => entry.title);

    private static CalendarItem Item(string title, string start, string end, bool isAllDay = false, string? location = null, string status = "confirmed") => CalendarItem.From(new(
        Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "single", title, location, new("zoned", start, "Europe/Berlin"), new("zoned", end, "Europe/Berlin"), start, end, isAllDay, "busy", "normal",
        status, false, false, null, null, false, false, false, [], null, true, false, "\"1\""));
}
