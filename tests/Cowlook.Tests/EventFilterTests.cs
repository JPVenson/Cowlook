using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class EventFilterTests
{
    private static readonly EventSummary Own = Event(busy: true, series: false);
    private static readonly EventSummary FreeSeries = Event(busy: false, series: true);
    private static readonly EventSummary Asked = Event(busy: true, series: true) with { HasAttendees = true, CanRespond = true, MyResponse = "needsAction" };
    private static readonly EventSummary Accepted = Asked with { MyResponse = "accepted", IsRecurring = false };

    [Theory]
    [InlineData("all", "all", "all", "Own FreeSeries Asked Accepted")]
    [InlineData("appointments", "all", "all", "Own FreeSeries")]
    [InlineData("meetings", "all", "all", "Asked Accepted")]
    [InlineData("unanswered", "all", "all", "Asked")]
    [InlineData("all", "busy", "all", "Own Asked Accepted")]
    [InlineData("all", "free", "all", "FreeSeries")]
    [InlineData("all", "all", "single", "Own Accepted")]
    [InlineData("meetings", "busy", "series", "Asked")]
    [InlineData("appointments", "free", "single", "")]
    public void Every_part_of_a_filter_has_to_fit(string kind, string showAs, string repetition, string expected)
    {
        var filter = new EventFilter(kind, showAs, repetition);
        var events = new[] { (nameof(Own), Own), (nameof(FreeSeries), FreeSeries), (nameof(Asked), Asked), (nameof(Accepted), Accepted) };
        Assert.Equal(expected, string.Join(' ', events.Where(entry => filter.Matches(entry.Item2)).Select(entry => entry.Item1)));
        Assert.Equal(expected.Split(' ').Length != events.Length, filter.IsOn);
    }

    [Fact]
    public void A_category_is_one_more_part_of_it()
    {
        var filter = new EventFilter(Category: "red");
        Assert.True(filter.IsOn);
        Assert.True(filter.Matches(Own with { Categories = ["Blue", "Red"] }));
        Assert.False(filter.Matches(Own));
        Assert.False((filter with { Kind = "meetings" }).Matches(Own with { Categories = ["Red"] }));
    }

    private static EventSummary Event(bool busy, bool series) => new(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "single", "Event", null, new("zoned", "2026-12-14T09:00:00", "Europe/Berlin"),
        new("zoned", "2026-12-14T10:00:00", "Europe/Berlin"), "2026-12-14T09:00:00", "2026-12-14T10:00:00", false, busy ? "busy" : "free", "normal", "confirmed", series, false, null, null, false, false, false, [], null,
        true, false, "\"1\"");
}
