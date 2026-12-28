using Cowlook.Client.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class LaterTimesTests
{
    [Theory]
    [InlineData("2026-12-28T09:20", true, "LaterToday 28 12:00|ThisEvening 28 18:00|TomorrowMorning 29 08:00|ThisWeekend 02 09:00|MondayMorning 04 08:00")]
    [InlineData("2026-12-28T21:00", true, "TomorrowMorning 29 08:00|ThisWeekend 02 09:00|MondayMorning 04 08:00")]
    [InlineData("2027-01-01T18:00", true, "LaterToday 01 21:00|TomorrowMorning 02 08:00|MondayMorning 04 08:00")]
    [InlineData("2027-01-03T10:00", true, "LaterToday 03 13:00|ThisEvening 03 18:00|TomorrowMorning 04 08:00|ThisWeekend 09 09:00")]
    [InlineData("2026-12-28T09:20", false, "ThisEvening 28 18:00|TomorrowMorning 29 08:00|MondayMorning 04 08:00")]
    public void Only_moments_that_make_sense_now_are_offered(string now, bool includesHours, string expected)
    {
        var local = DateTime.Parse(now, System.Globalization.CultureInfo.InvariantCulture);
        var times = LaterTimes.Create(new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local)), includesHours);
        Assert.Equal(expected, string.Join('|', times.Select(entry => $"{entry.Label} {entry.Time:dd HH:mm}")));
    }
}
