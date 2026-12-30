using Cowlook.Client.Core.Services.Calendars;
using Xunit;

namespace Cowlook.Tests;

public sealed class SecondZoneTests
{
    [Theory]
    [InlineData("2027-01-04", 9, "Europe/Berlin", "America/New_York", "2027-01-04 03:00")]
    [InlineData("2027-01-04", 9, "Europe/Berlin", "Asia/Kolkata", "2027-01-04 13:30")]
    [InlineData("2027-01-04", 3, "Europe/Berlin", "America/New_York", "2027-01-03 21:00")]
    [InlineData("2027-03-22", 9, "Europe/Berlin", "America/New_York", "2027-03-22 04:00")]
    [InlineData("2027-03-28", 2, "Europe/Berlin", "UTC", "2027-03-28 01:00")]
    public void The_other_clock_follows_the_day(string day, int hour, string zone, string other, string expected) =>
        Assert.Equal(expected, SecondZone.Convert(DateOnly.Parse(day, null), hour, zone, other)?.ToString("yyyy-MM-dd HH:mm", null));

    [Fact]
    public void An_unknown_zone_has_no_clock()
    {
        Assert.Null(SecondZone.Convert(new(2027, 1, 4), 9, "Europe/Berlin", "Mars/Olympus"));
        Assert.Equal("New York", SecondZone.NameOf("America/New_York"));
        Assert.Equal("UTC", SecondZone.NameOf("UTC"));
    }
}
