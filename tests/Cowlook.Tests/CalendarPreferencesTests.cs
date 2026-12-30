using Cowlook.Client.Core.Services.Calendars;
using Xunit;

namespace Cowlook.Tests;

public sealed class CalendarPreferencesTests
{
    [Theory]
    [InlineData("none", 60, "09:00 10:00")]
    [InlineData("endEarly", 30, "09:00 09:25")]
    [InlineData("endEarly", 60, "09:00 09:50")]
    [InlineData("startLate", 45, "09:05 09:45")]
    [InlineData("startLate", 120, "09:10 11:00")]
    [InlineData("endEarly", 9, "09:00 09:09")]
    [InlineData("endEarly", 1440, "09:00 09:00")]
    public void A_break_is_left_where_there_is_room_for_one(string shorten, int minutes, string expected)
    {
        var start = new DateTime(2026, 12, 30, 9, 0, 0);
        var (from, to) = (CalendarPreferences.Default with { Shorten = shorten }).LeaveBreak(start, start.AddMinutes(minutes));
        Assert.Equal(expected, $"{from:HH:mm} {to:HH:mm}");
        Assert.Equal(minutes == 1440, to.Date > from.Date);
    }

    [Fact]
    public void How_long_new_events_are_comes_from_the_settings()
    {
        var preferences = CalendarPreferences.From(new("auto", ["monday"], new("08:00", "17:00"), 30, 15, false, false, DefaultDurationMinutes: 45, Shorten: "endEarly", ShortenShort: 8, ShortenLong: 20), null);
        Assert.Equal((TimeSpan.FromMinutes(45), "endEarly", 8, 20), (preferences.DefaultDuration, preferences.Shorten, preferences.ShortenShort, preferences.ShortenLong));
    }
}
