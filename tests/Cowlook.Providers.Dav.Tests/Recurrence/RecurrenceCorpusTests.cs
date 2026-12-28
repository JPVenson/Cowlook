using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Recurrence;

/// <summary>Every rule example of RFC 5545, 3.8.5.3 with the dates the RFC names, and what the RFC leaves to the reader.</summary>
public sealed class RecurrenceCorpusTests
{
    private const string NewYork = "America/New_York";

    [Theory]
    [InlineData("1997-09-02", "FREQ=DAILY;COUNT=10", "9/2 9/3 9/4 9/5 9/6 9/7 9/8 9/9 9/10 9/11")]
    [InlineData("1997-09-02", "FREQ=DAILY;INTERVAL=2", "9/2 9/4 9/6 9/8 9/10 9/12 9/14 9/16 9/18 9/20 9/22 9/24 9/26 9/28 9/30 10/2 ...")]
    [InlineData("1997-09-02", "FREQ=DAILY;INTERVAL=10;COUNT=5", "9/2 9/12 9/22 10/2 10/12")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;COUNT=10", "9/2 9/9 9/16 9/23 9/30 10/7 10/14 10/21 10/28 11/4")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;UNTIL=19971224T000000Z",
        "9/2 9/9 9/16 9/23 9/30 10/7 10/14 10/21 10/28 11/4 11/11 11/18 11/25 12/2 12/9 12/16 12/23")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;INTERVAL=2;WKST=SU",
        "9/2 9/16 9/30 10/14 10/28 11/11 11/25 12/9 12/23 1998/1/6 1/20 2/3 2/17 ...")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;UNTIL=19971007T000000Z;WKST=SU;BYDAY=TU,TH", "9/2 9/4 9/9 9/11 9/16 9/18 9/23 9/25 9/30 10/2")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;COUNT=10;WKST=SU;BYDAY=TU,TH", "9/2 9/4 9/9 9/11 9/16 9/18 9/23 9/25 9/30 10/2")]
    [InlineData("1997-09-01", "FREQ=WEEKLY;INTERVAL=2;UNTIL=19971224T000000Z;WKST=SU;BYDAY=MO,WE,FR",
        "9/1 9/3 9/5 9/15 9/17 9/19 9/29 10/1 10/3 10/13 10/15 10/17 10/27 10/29 10/31 11/10 11/12 11/14 11/24 11/26 11/28 12/8 12/10 12/12 12/22")]
    [InlineData("1997-09-02", "FREQ=WEEKLY;INTERVAL=2;COUNT=8;WKST=SU;BYDAY=TU,TH", "9/2 9/4 9/16 9/18 9/30 10/2 10/14 10/16")]
    [InlineData("1997-09-05", "FREQ=MONTHLY;COUNT=10;BYDAY=1FR", "9/5 10/3 11/7 12/5 1998/1/2 2/6 3/6 4/3 5/1 6/5")]
    [InlineData("1997-09-05", "FREQ=MONTHLY;UNTIL=19971224T000000Z;BYDAY=1FR", "9/5 10/3 11/7 12/5")]
    [InlineData("1997-09-07", "FREQ=MONTHLY;INTERVAL=2;COUNT=10;BYDAY=1SU,-1SU", "9/7 9/28 11/2 11/30 1998/1/4 1/25 3/1 3/29 5/3 5/31")]
    [InlineData("1997-09-22", "FREQ=MONTHLY;COUNT=6;BYDAY=-2MO", "9/22 10/20 11/17 12/22 1998/1/19 2/16")]
    [InlineData("1997-09-28", "FREQ=MONTHLY;BYMONTHDAY=-3", "9/28 10/29 11/28 12/29 1998/1/29 2/26 ...")]
    [InlineData("1997-09-02", "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=2,15", "9/2 9/15 10/2 10/15 11/2 11/15 12/2 12/15 1998/1/2 1/15")]
    [InlineData("1997-09-30", "FREQ=MONTHLY;COUNT=10;BYMONTHDAY=1,-1", "9/30 10/1 10/31 11/1 11/30 12/1 12/31 1998/1/1 1/31 2/1")]
    [InlineData("1997-09-10", "FREQ=MONTHLY;INTERVAL=18;COUNT=10;BYMONTHDAY=10,11,12,13,14,15",
        "9/10 9/11 9/12 9/13 9/14 9/15 1999/3/10 3/11 3/12 3/13")]
    [InlineData("1997-09-02", "FREQ=MONTHLY;INTERVAL=2;BYDAY=TU",
        "9/2 9/9 9/16 9/23 9/30 11/4 11/11 11/18 11/25 1998/1/6 1/13 1/20 1/27 3/3 3/10 3/17 3/24 3/31 ...")]
    [InlineData("1997-06-10", "FREQ=YEARLY;COUNT=10;BYMONTH=6,7", "6/10 7/10 1998/6/10 7/10 1999/6/10 7/10 2000/6/10 7/10 2001/6/10 7/10")]
    [InlineData("1997-03-10", "FREQ=YEARLY;INTERVAL=2;COUNT=10;BYMONTH=1,2,3",
        "3/10 1999/1/10 2/10 3/10 2001/1/10 2/10 3/10 2003/1/10 2/10 3/10")]
    [InlineData("1997-01-01", "FREQ=YEARLY;INTERVAL=3;COUNT=10;BYYEARDAY=1,100,200",
        "1/1 4/10 7/19 2000/1/1 4/9 7/18 2003/1/1 4/10 7/19 2006/1/1")]
    [InlineData("1997-05-19", "FREQ=YEARLY;BYDAY=20MO", "5/19 1998/5/18 1999/5/17 ...")]
    [InlineData("1997-05-12", "FREQ=YEARLY;BYWEEKNO=20;BYDAY=MO", "5/12 1998/5/11 1999/5/17 ...")]
    [InlineData("1997-03-13", "FREQ=YEARLY;BYMONTH=3;BYDAY=TH", "3/13 3/20 3/27 1998/3/5 3/12 3/19 3/26 1999/3/4 3/11 3/18 3/25 ...")]
    [InlineData("1997-06-05", "FREQ=YEARLY;BYDAY=TH;BYMONTH=6,7,8",
        "6/5 6/12 6/19 6/26 7/3 7/10 7/17 7/24 7/31 8/7 8/14 8/21 8/28 1998/6/4 ...")]
    [InlineData("1997-09-13", "FREQ=MONTHLY;BYDAY=SA;BYMONTHDAY=7,8,9,10,11,12,13",
        "9/13 10/11 11/8 12/13 1998/1/10 2/7 3/7 4/11 5/9 6/13 ...")]
    [InlineData("1996-11-05", "FREQ=YEARLY;INTERVAL=4;BYMONTH=11;BYDAY=TU;BYMONTHDAY=2,3,4,5,6,7,8", "11/5 2000/11/7 2004/11/2 ...")]
    [InlineData("1997-09-04", "FREQ=MONTHLY;COUNT=3;BYDAY=TU,WE,TH;BYSETPOS=3", "9/4 10/7 11/6")]
    [InlineData("1997-09-29", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-2", "9/29 10/30 11/27 12/30 1998/1/29 2/26 3/30 ...")]
    [InlineData("1997-08-05", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=MO", "8/5 8/10 8/19 8/24")]
    [InlineData("1997-08-05", "FREQ=WEEKLY;INTERVAL=2;COUNT=4;BYDAY=TU,SU;WKST=SU", "8/5 8/17 8/19 8/31")]
    [InlineData("2007-01-15", "FREQ=MONTHLY;BYMONTHDAY=15,30;COUNT=5", "1/15 1/30 2/15 3/15 3/30")]
    // Beyond the RFC.
    [InlineData("2024-01-31", "FREQ=MONTHLY;COUNT=4", "1/31 3/31 5/31 7/31")]
    [InlineData("2024-02-29", "FREQ=YEARLY;COUNT=3", "2/29 2028/2/29 2032/2/29")]
    [InlineData("2026-12-28", "FREQ=YEARLY;BYWEEKNO=53;BYDAY=MO,SU;COUNT=3", "12/28 2027/1/3 2032/12/27")]
    [InlineData("2027-12-31", "FREQ=YEARLY;BYYEARDAY=-1;COUNT=3", "12/31 2028/12/31 2029/12/31")]
    [InlineData("2027-01-29", "FREQ=MONTHLY;BYDAY=5FR;COUNT=4", "1/29 4/30 7/30 10/29")]
    [InlineData("2027-03-16", "FREQ=YEARLY;BYMONTHDAY=16;COUNT=3", "3/16 2028/3/16 2029/3/16")]
    [InlineData("2027-01-04", "FREQ=DAILY;BYDAY=MO,TU,WE,TH,FR;COUNT=7", "1/4 1/5 1/6 1/7 1/8 1/11 1/12")]
    [InlineData("2027-01-01", "FREQ=DAILY;BYMONTH=1;BYMONTHDAY=1;COUNT=3", "1/1 2028/1/1 2029/1/1")]
    [InlineData("2027-01-04", "FREQ=WEEKLY;BYDAY=MO,TU,WE;BYSETPOS=-1,1;COUNT=4", "1/4 1/6 1/11 1/13")]
    [InlineData("2027-01-04", "FREQ=WEEKLY", "1/4 1/11 1/18 ...")]
    public void The_dates_of_a_rule_are_those_of_the_rfc(string start, string rule, string expected)
    {
        var seriesStart = Samples.In(NewYork, start + "T09:00");
        var dates = ReadDates(expected, seriesStart.Date.Year);
        var isOpen = expected.EndsWith("...", StringComparison.Ordinal);

        var result = Expand(seriesStart, rule);

        var actual = result.Starts.Select(item => item.Local).ToList();
        Assert.Equal(dates.Select(date => date.At(new(9, 0))), isOpen ? actual.Take(dates.Count) : actual);
        Assert.Equal(ExpansionStatus.Complete, result.Status);
    }

    [Theory]
    [InlineData("FREQ=DAILY;UNTIL=19971224T000000Z", 113)]
    [InlineData("FREQ=YEARLY;UNTIL=20000131T140000Z;BYMONTH=1;BYDAY=SU,MO,TU,WE,TH,FR,SA", 93)]
    [InlineData("FREQ=DAILY;UNTIL=20000131T140000Z;BYMONTH=1", 93)]
    public void Long_examples_of_the_rfc_have_the_right_number_of_dates(string rule, int expected)
    {
        var start = Samples.In(NewYork, rule.Contains("BYMONTH", StringComparison.Ordinal) ? "1998-01-01T09:00" : "1997-09-02T09:00");
        Assert.Equal(expected, Expand(start, rule).Starts.Count);
    }

    [Theory]
    [InlineData("FREQ=HOURLY;INTERVAL=3;UNTIL=19970902T210000Z", "09:00 12:00 15:00")]
    [InlineData("FREQ=MINUTELY;INTERVAL=15;COUNT=6", "09:00 09:15 09:30 09:45 10:00 10:15")]
    [InlineData("FREQ=MINUTELY;INTERVAL=90;COUNT=4", "09:00 10:30 12:00 13:30")]
    [InlineData("FREQ=SECONDLY;INTERVAL=1800;COUNT=3", "09:00 09:30 10:00")]
    [InlineData("FREQ=HOURLY;BYMINUTE=0,30;COUNT=4", "09:00 09:30 10:00 10:30")]
    [InlineData("FREQ=HOURLY;BYMINUTE=0,15,30,45;BYSETPOS=1,-1;COUNT=4", "09:00 09:45 10:00 10:45")]
    [InlineData("FREQ=DAILY;BYHOUR=9,17;BYMINUTE=0,30;BYSETPOS=1,-1;COUNT=2", "09:00 17:30")]
    public void Rules_can_repeat_within_a_day(string rule, string expected)
    {
        var result = Expand(Samples.In(NewYork, "1997-09-02T09:00"), rule);
        Assert.Equal(expected.Split(' ').Select(time => $"1997-09-02T{time}-04:00"), result.Starts.Select(Samples.Format));
    }

    [Theory]
    [InlineData("FREQ=DAILY;BYHOUR=9,10,11,12,13,14,15,16;BYMINUTE=0,20,40")]
    [InlineData("FREQ=MINUTELY;INTERVAL=20;BYHOUR=9,10,11,12,13,14,15,16")]
    public void Every_20_minutes_in_the_working_day_can_be_said_in_two_ways(string rule)
    {
        var start = Samples.In(NewYork, "1997-09-02T09:00");
        var starts = Samples.Expander.Expand(new(start, [rule], []),
            new(start.Instant!.Value, start.Instant.Value + Duration.FromDays(3)), ExpansionLimits.Default).Starts;
        Assert.Equal(72, starts.Count);
        Assert.All(starts, item => Assert.InRange(item.Local.Hour, 9, 16));
        Assert.Equal("1997-09-03T16:40-04:00", Samples.Format(starts[47]));
    }

    [Fact]
    public void Friday_the_13th_starts_with_a_day_that_is_excluded()
    {
        var item = Samples.Parse(Samples.Event("DTSTART;TZID=America/New_York:19970902T090000",
            "EXDATE;TZID=America/New_York:19970902T090000", "RRULE:FREQ=MONTHLY;BYDAY=FR;BYMONTHDAY=13"));
        var occurrences = Samples.Occurrences.Build(item, Samples.Window(1997, 2001), ExpansionLimits.Default).Items;
        Assert.Equal(["1998-02-13", "1998-03-13", "1998-11-13", "1999-08-13", "2000-10-13"],
            occurrences.Select(occurrence => occurrence.Start.Date.ToString("uuuu-MM-dd", null)));
    }

    [Fact]
    public void The_start_is_an_occurrence_even_if_the_rule_does_not_name_it_and_counts()
    {
        var result = Expand(Samples.In("Europe/Berlin", "2027-01-05T09:00"), "FREQ=WEEKLY;BYDAY=MO;COUNT=3");
        Assert.Equal(["2027-01-05T09:00+01:00", "2027-01-11T09:00+01:00", "2027-01-18T09:00+01:00"], result.Starts.Select(Samples.Format));
    }

    [Theory]
    [InlineData("20270110T080000Z", 7)] // Exactly the last one: 09:00 in Berlin.
    [InlineData("20270110T075959Z", 6)]
    [InlineData("20270110", 7)] // Not allowed, but common. The whole day counts.
    [InlineData("20270110T090000", 7)] // Local time instead of UTC.
    [InlineData("20270110T085959", 6)]
    public void Until_is_inclusive_in_every_form(string until, int expected)
    {
        var result = Expand(Samples.In("Europe/Berlin", "2027-01-04T09:00"), "FREQ=DAILY;UNTIL=" + until);
        Assert.Equal(expected, result.Starts.Count);
    }

    [Theory]
    [InlineData("20270110", 7)]
    [InlineData("20270110T000000Z", 7)] // As Outlook writes it.
    [InlineData("20270110T235959Z", 7)]
    public void Until_of_an_all_day_series_is_a_date(string until, int expected) =>
        Assert.Equal(expected, Expand(Samples.Day(2027, 1, 4), "FREQ=DAILY;UNTIL=" + until).Starts.Count);

    [Fact]
    public void A_floating_series_stays_floating()
    {
        var result = Expand(EventTime.Floating(Samples.Local("2027-03-27T02:30")), "FREQ=DAILY;COUNT=3");
        Assert.Equal(["2027-03-27T02:30", "2027-03-28T02:30", "2027-03-29T02:30"], result.Starts.Select(Samples.Format));
        Assert.All(result.Starts, start => Assert.Null(start.Instant));
    }

    [Fact]
    public void Extra_dates_join_the_rule_without_doubles_and_do_not_count()
    {
        var start = Samples.In("Europe/Berlin", "2027-01-04T09:00");
        var result = Samples.Expander.Expand(new(start, ["FREQ=DAILY;COUNT=3"],
            [EventTime.Utc(Instant.FromUtc(2027, 1, 5, 8, 0)), Samples.In("Europe/Berlin", "2027-01-09T14:00")]),
            Samples.Window(2027, 2028), ExpansionLimits.Default);
        Assert.Equal(["2027-01-04T09:00+01:00", "2027-01-05T09:00+01:00", "2027-01-06T09:00+01:00", "2027-01-09T14:00+01:00"],
            result.Starts.Select(Samples.Format));
    }

    [Fact]
    public void A_distant_window_gives_the_same_dates_as_a_long_one()
    {
        var start = Samples.In("Europe/Berlin", "2001-01-31T09:00");
        foreach (var rule in new[]
        {
            "FREQ=DAILY;INTERVAL=3", "FREQ=WEEKLY;INTERVAL=5;BYDAY=WE,FR", "FREQ=MONTHLY;INTERVAL=7;BYDAY=-1FR",
            "FREQ=YEARLY;INTERVAL=2;BYWEEKNO=1,52", "FREQ=HOURLY;INTERVAL=7", "FREQ=MONTHLY;BYMONTHDAY=31"
        })
        {
            var all = Samples.Expander.Expand(new(start, [rule], []), Samples.Window(2001, 2040), new(1_000_000, 1_000_000, TimeSpan.FromMinutes(1)));
            var window = Samples.Window(2037, 2038);
            var late = Samples.Expander.Expand(new(start, [rule], []), window, ExpansionLimits.Default);
            Assert.Equal(all.Starts.Where(item => window.Contains(item.CoarseInstant)).Select(Samples.Format), late.Starts.Select(Samples.Format));
            Assert.NotEmpty(late.Starts);
        }
    }

    [Theory]
    [InlineData("FREQ=DAILY;COUNT=5", "2027-01-08")]
    [InlineData("FREQ=WEEKLY;UNTIL=20270201T000000Z", "2027-01-25")]
    [InlineData("FREQ=DAILY", null)]
    [InlineData("FREQ=SECONDLY;COUNT=999999999", null)]
    public void The_last_occurrence_is_known_if_there_is_one(string rule, string? expected)
    {
        var last = Samples.Expander.FindLast(new(Samples.In("Europe/Berlin", "2027-01-04T09:00"), [rule], []), ExpansionLimits.Default);
        Assert.Equal(expected, last?.Date.ToString("uuuu-MM-dd", null));
    }

    private static ExpansionResult Expand(EventTime start, string rule) => Samples.Expander.Expand(new(start, [rule], []),
        new(start.CoarseInstant, start.CoarseInstant + Duration.FromDays(366 * 12)), new(10_000, 1_000, TimeSpan.FromSeconds(10)));

    /// <summary>Reads "9/2 1998/1/6 1/20": a year holds until the next one is named.</summary>
    private static List<LocalDate> ReadDates(string text, int year)
    {
        var dates = new List<LocalDate>();
        foreach (var parts in text.Split(' ').Where(item => item != "...").Select(item => item.Split('/').Select(int.Parse).ToArray()))
        {
            year = parts.Length == 3 ? parts[0] : year;
            dates.Add(new(year, parts[^2], parts[^1]));
        }

        return dates;
    }
}
