using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Recurrence;

/// <summary>Series across clock changes and in unusual zones (architecture/09, 8.5).</summary>
public sealed class ClockChangeTests
{
    [Theory]
    [InlineData("Europe/Berlin", "2027-03-22T09:00", "2027-03-22T09:00+01:00 2027-03-29T09:00+02:00 2027-04-05T09:00+02:00")]
    [InlineData("Europe/Berlin", "2027-10-25T09:00", "2027-10-25T09:00+02:00 2027-11-01T09:00+01:00 2027-11-08T09:00+01:00")]
    [InlineData("America/New_York", "2027-03-08T09:00", "2027-03-08T09:00-05:00 2027-03-15T09:00-04:00 2027-03-22T09:00-04:00")]
    [InlineData("America/New_York", "2027-11-01T09:00", "2027-11-01T09:00-04:00 2027-11-08T09:00-05:00 2027-11-15T09:00-05:00")]
    [InlineData("Australia/Lord_Howe", "2027-03-29T09:00", "2027-03-29T09:00+11:00 2027-04-05T09:00+10:30 2027-04-12T09:00+10:30")]
    [InlineData("Asia/Kathmandu", "2027-03-22T09:00", "2027-03-22T09:00+05:45 2027-03-29T09:00+05:45 2027-04-05T09:00+05:45")]
    public void A_weekly_meeting_keeps_its_local_time(string zone, string start, string expected) =>
        Assert.Equal(expected.Split(' '), Expand(zone, start, "FREQ=WEEKLY;COUNT=3"));

    [Theory]
    // 02:30 does not exist on 28 March and is 03:30 on that day only.
    [InlineData("Europe/Berlin", "2027-03-27T02:30", "2027-03-27T02:30+01:00 2027-03-28T03:30+02:00 2027-03-29T02:30+02:00")]
    // 02:30 exists twice on 31 October. The first one counts.
    [InlineData("Europe/Berlin", "2027-10-30T02:30", "2027-10-30T02:30+02:00 2027-10-31T02:30+02:00 2027-11-01T02:30+01:00")]
    [InlineData("America/New_York", "2027-03-13T02:30", "2027-03-13T02:30-05:00 2027-03-14T03:30-04:00 2027-03-15T02:30-04:00")]
    // The clock moves by half an hour: 02:15 becomes 02:45.
    [InlineData("Australia/Lord_Howe", "2027-10-02T02:15", "2027-10-02T02:15+10:30 2027-10-03T02:45+11:00 2027-10-04T02:15+11:00")]
    // A series that starts in the gap recurs at the time that was meant.
    [InlineData("Europe/Berlin", "2027-03-28T02:30", "2027-03-28T03:30+02:00 2027-03-29T02:30+02:00 2027-03-30T02:30+02:00")]
    public void A_time_in_the_gap_moves_and_a_double_time_is_the_first(string zone, string start, string expected) =>
        Assert.Equal(expected.Split(' '), Expand(zone, start, "FREQ=DAILY;COUNT=3"));

    [Fact]
    public void Apia_had_no_30_December_2011()
    {
        // 09:00 on the 30th is 09:00 on the 31st, which is there anyway. It appears and counts once.
        Assert.Equal(["2011-12-28T09:00-10:00", "2011-12-29T09:00-10:00", "2011-12-31T09:00+14:00", "2012-01-01T09:00+14:00"],
            Expand("Pacific/Apia", "2011-12-28T09:00", "FREQ=DAILY;COUNT=4"));
    }

    [Fact]
    public void An_hourly_rule_does_not_double_the_hour_after_the_gap()
    {
        Assert.Equal(["2027-03-28T00:30+01:00", "2027-03-28T01:30+01:00", "2027-03-28T03:30+02:00", "2027-03-28T04:30+02:00"],
            Expand("Europe/Berlin", "2027-03-28T00:30", "FREQ=HOURLY;COUNT=4"));
    }

    [Fact]
    public void Hours_named_by_the_rule_are_right_on_the_day_of_the_change()
    {
        // Ical.Net 5.2.4 gives 00:15 here.
        Assert.Equal(["2024-03-30T14:15+01:00", "2024-03-31T01:15+01:00", "2024-03-31T14:15+02:00"],
            Expand("Europe/Berlin", "2024-03-30T14:15", "FREQ=DAILY;BYHOUR=1,14;COUNT=3"));
    }

    [Fact]
    public void An_exact_length_and_a_nominal_length_differ_across_the_change()
    {
        var exact = Samples.ReadEvent(Samples.Event("DTSTART;TZID=Europe/Berlin:20270320T220000",
            "DTEND;TZID=Europe/Berlin:20270321T220000", "RRULE:FREQ=WEEKLY;COUNT=2"));
        var nominal = Samples.ReadEvent(Samples.Event("DTSTART;TZID=Europe/Berlin:20270320T220000", "DURATION:P1D", "RRULE:FREQ=WEEKLY;COUNT=2"));
        var crossing = Samples.In("Europe/Berlin", "2027-03-27T22:00");
        Assert.Equal("2027-03-28T23:00+02:00", Samples.Format(OccurrenceBuilder.EndOf(exact, crossing)));
        Assert.Equal("2027-03-28T22:00+02:00", Samples.Format(OccurrenceBuilder.EndOf(nominal, crossing)));
    }

    [Fact]
    public void A_flight_keeps_the_zones_of_both_ends()
    {
        var flight = Samples.ReadEvent(Samples.Event("DTSTART;TZID=Europe/Berlin:20270104T100000",
            "DTEND;TZID=America/New_York:20270104T130000", "RRULE:FREQ=WEEKLY;COUNT=2"));
        var end = OccurrenceBuilder.EndOf(flight, Samples.In("Europe/Berlin", "2027-01-11T10:00"));
        Assert.Equal("2027-01-11T13:00-05:00", Samples.Format(end));
        Assert.Equal("America/New_York", end.Zone!.Id);
    }

    [Theory]
    [InlineData("Pacific/Auckland")]
    [InlineData("America/Los_Angeles")]
    [InlineData("Asia/Kathmandu")]
    public void An_all_day_event_is_on_its_date_in_every_zone(string zone)
    {
        var content = Samples.Parse(Samples.Event("DTSTART;VALUE=DATE:20270104", "DTEND;VALUE=DATE:20270105"));
        var display = DateTimeZoneProviders.Tzdb[zone];
        Interval Of(LocalDate day) => new(display.AtStartOfDay(day).ToInstant(), display.AtStartOfDay(day.PlusDays(1)).ToInstant());
        bool IsVisible(LocalDate day) => Samples.Occurrences.Build(content, Of(day), ExpansionLimits.Default).Items
            .Any(item => item.Overlaps(Of(day), display));

        Assert.True(IsVisible(new(2027, 1, 4)));
        Assert.False(IsVisible(new(2027, 1, 3)));
        Assert.False(IsVisible(new(2027, 1, 5)));
    }

    [Fact]
    public void Days_are_not_24_hours_long()
    {
        // Two days across the change: 47 hours in Berlin.
        var berlin = DateTimeZoneProviders.Tzdb["Europe/Berlin"];
        var start = Samples.Day(2027, 3, 27).ToInstant(berlin);
        var end = Samples.Day(2027, 3, 29).ToInstant(berlin);
        Assert.Equal(Duration.FromHours(47), end - start);
    }

    private static IEnumerable<string> Expand(string zone, string start, string rule)
    {
        var first = Samples.In(zone, start);
        return Samples.Expander.Expand(new(first, [rule], []),
            new(first.Instant!.Value, first.Instant.Value + Duration.FromDays(365)), ExpansionLimits.Default).Starts.Select(Samples.Format);
    }
}
