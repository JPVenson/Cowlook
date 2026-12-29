using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Server.Services.Groupware;
using NodaTime;
using NodaTime.Text;
using Xunit;

namespace Cowlook.Tests;

public sealed class HolidayTests
{
    [Fact]
    public void Every_region_that_is_offered_has_rules() => Assert.Equal(HolidayRegions.All.Select(region => region.Id).Order(StringComparer.Ordinal), HolidayCalendar.Regions.Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("Europe/Vienna", "at")]
    [InlineData("Europe/London", "gb-eng")]
    [InlineData("Asia/Tokyo", null)]
    public void The_time_zone_suggests_a_region(string zone, string? expected) => Assert.Equal(expected, HolidayRegions.Suggest(zone)?.Id);

    [Theory]
    [InlineData(2024, "2024-03-31")]
    [InlineData(2025, "2025-04-20")]
    [InlineData(2027, "2027-03-28")]
    [InlineData(2038, "2038-04-25")]
    [InlineData(2285, "2285-03-22")]
    public void Easter_is_on_the_right_Sunday(int year, string expected) => Assert.Equal(expected, LocalDatePattern.Iso.Format(HolidayCalendar.Easter(year)));

    [Theory]
    [InlineData("de", 2027, "01-01 03-26 03-29 05-01 05-06 05-17 10-03 12-25 12-26")]
    [InlineData("de-by", 2027, "01-01 01-06 03-26 03-29 05-01 05-06 05-17 05-27 08-15 10-03 11-01 12-25 12-26")]
    [InlineData("de-sn", 2027, "01-01 03-26 03-29 05-01 05-06 05-17 10-03 10-31 11-17 12-25 12-26")]
    [InlineData("de-be", 2028, "01-01 03-08 04-14 04-17 05-01 05-25 06-05 06-17 10-03 12-25 12-26")]
    [InlineData("at", 2027, "01-01 01-06 03-29 05-01 05-06 05-17 05-27 08-15 10-26 11-01 12-08 12-25 12-26")]
    [InlineData("gb-eng", 2027, "01-01 03-26 03-29 05-03 05-31 08-30 12-25 12-26 12-27 12-28")]
    [InlineData("gb-sct", 2028, "01-01 01-02 01-03 01-04 04-14 05-01 05-29 08-07 11-30 12-25 12-26")]
    [InlineData("gb-sct", 2023, "01-01 01-02 01-02 01-03 04-07 05-01 05-29 08-07 11-30 12-25 12-26")]
    [InlineData("nl", 2031, "01-01 04-13 04-14 04-26 05-05 05-22 06-01 06-02 12-25 12-26")]
    [InlineData("ie", 2030, "01-01 02-01 03-17 04-22 05-06 06-03 08-05 10-28 12-25 12-26")]
    [InlineData("it", 2025, "01-01 01-06 04-20 04-21 04-25 05-01 06-02 08-15 11-01 12-08 12-25 12-26")]
    [InlineData("us", 2027, "01-01 01-18 02-15 05-31 06-18 06-19 07-04 07-05 09-06 10-11 11-11 11-25 12-24 12-25")]
    public void Holidays_are_where_the_law_puts_them(string region, int year, string expected) =>
        Assert.Equal(expected, string.Join(' ', HolidayCalendar.List(region, year).Select(holiday => LocalDatePattern.CreateWithInvariantCulture("MM-dd").Format(holiday.Date))));

    [Fact]
    public async Task The_file_is_written_anew_only_in_another_year()
    {
        var clock = new ManualClock(new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
        var feed = new HolidayFeed("de-by", "de", clock);
        var (content, version) = (await feed.FetchAsync(null, TestContext.Current.CancellationToken))!.Value;
        var text = Encoding.UTF8.GetString(content);
        Assert.Contains("DTSTART;VALUE=DATE:20270106\r\nSUMMARY:Heilige Drei Könige\r\nTRANSP:TRANSPARENT\r\n", text, StringComparison.Ordinal);
        Assert.Null(await feed.FetchAsync(version, TestContext.Current.CancellationToken));
        clock.Advance(TimeSpan.FromDays(7));
        Assert.NotNull(await feed.FetchAsync(version, TestContext.Current.CancellationToken));
    }
}
