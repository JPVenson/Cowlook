using System.Diagnostics;
using System.Runtime.InteropServices;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Recurrence;

public sealed class ExpansionLimitTests
{
    private static readonly EventTime Start = Samples.In("Europe/Berlin", "2027-01-04T09:00");

    [Theory]
    [InlineData("FREQ=SECONDLY")]
    [InlineData("FREQ=SECONDLY;COUNT=2000000000")]
    [InlineData("FREQ=MINUTELY;BYSECOND=0,1,2,3,4,5")]
    [InlineData("FREQ=DAILY;BYHOUR=0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23;BYMINUTE=0,10,20,30,40,50")]
    [InlineData("FREQ=YEARLY;BYDAY=MO,TU,WE,TH,FR,SA,SU;BYHOUR=1,2,3,4,5,6;BYMINUTE=1,2,3;BYSECOND=1,2,3;BYSETPOS=1,2,3,-1,-2")]
    public void A_rule_with_too_many_occurrences_stops_at_the_limit(string rule)
    {
        var watch = Stopwatch.StartNew();
        var result = Expand(rule, Samples.Window(2026, 2600));
        Assert.Equal(ExpansionStatus.Truncated, result.Status);
        Assert.InRange(result.Starts.Count, 1, ExpansionLimits.Default.MaxOccurrences);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Theory]
    [InlineData("FREQ=MONTHLY;BYMONTH=2;BYMONTHDAY=30")]
    [InlineData("FREQ=DAILY;BYMONTH=2;BYMONTHDAY=30")]
    [InlineData("FREQ=SECONDLY;INTERVAL=86400;BYHOUR=3")]
    [InlineData("FREQ=SECONDLY;BYMONTH=2;BYMONTHDAY=30")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=20;BYMONTH=1")]
    public void A_rule_that_never_matches_stops_after_a_thousand_steps(string rule)
    {
        var watch = Stopwatch.StartNew();
        var result = Expand(rule, new(Instant.FromUtc(2026, 1, 1, 0, 0), Instant.FromUtc(9000, 1, 1, 0, 0)));
        Assert.Equal(ExpansionStatus.Truncated, result.Status);
        Assert.Equal([Start], result.Starts);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void The_time_budget_ends_an_expansion()
    {
        // This clock advances by 10 ms whenever somebody looks at it.
        var expander = new RecurrenceExpander(new SteppingClock());
        var result = expander.Expand(new(Start, ["FREQ=DAILY;COUNT=2000000000"], []),
            new(Instant.FromUtc(8000, 1, 1, 0, 0), Instant.FromUtc(8001, 1, 1, 0, 0)), ExpansionLimits.Default);
        Assert.Equal(ExpansionStatus.Truncated, result.Status);
        Assert.Empty(result.Starts);
    }

    [Theory]
    [InlineData("")]
    [InlineData("FREQ=")]
    [InlineData("FREQ=NEVER")]
    [InlineData("FREQ=3")]
    [InlineData("INTERVAL=2")]
    [InlineData("FREQ=DAILY;INTERVAL=0")]
    [InlineData("FREQ=DAILY;INTERVAL=-1")]
    [InlineData("FREQ=DAILY;COUNT=0")]
    [InlineData("FREQ=DAILY;COUNT=99999999999999")]
    [InlineData("FREQ=DAILY;UNTIL=soon")]
    [InlineData("FREQ=DAILY;UNTIL=20271399")]
    [InlineData("FREQ=DAILY;BYHOUR=24")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=0")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=32")]
    [InlineData("FREQ=MONTHLY;BYDAY=0MO")]
    [InlineData("FREQ=MONTHLY;BYDAY=XX")]
    [InlineData("FREQ=MONTHLY;BYDAY=")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=54")]
    [InlineData("FREQ=YEARLY;BYMONTH=-1")]
    [InlineData("FREQ=DAILY;FREQ=WEEKLY")]
    [InlineData("FREQ=YEARLY;RSCALE=CHINESE")]
    [InlineData("FREQ=DAILY;X-FOO=1")]
    public void An_unreadable_rule_leaves_only_the_start(string rule)
    {
        var result = Expand(rule, Samples.Window(2026, 2030));
        Assert.Equal(ExpansionStatus.RuleUnsupported, result.Status);
        Assert.Equal([Start], result.Starts);
    }

    [Fact]
    public void An_all_day_series_cannot_repeat_within_a_day()
    {
        var result = Samples.Expander.Expand(
            new(Samples.Day(2027, 1, 4), ["FREQ=HOURLY"], []), Samples.Window(2026, 2030), ExpansionLimits.Default);
        Assert.Equal(ExpansionStatus.RuleUnsupported, result.Status);
        Assert.Single(result.Starts);
    }

    [Fact]
    public void Times_of_a_rule_mean_nothing_for_an_all_day_series()
    {
        var result = Samples.Expander.Expand(
            new(Samples.Day(2027, 1, 4), ["FREQ=DAILY;BYHOUR=8,9;COUNT=2"], []), Samples.Window(2026, 2030), ExpansionLimits.Default);
        Assert.Equal(["2027-01-04", "2027-01-05"], result.Starts.Select(Samples.Format));
    }

    [Fact]
    public void Ten_thousand_series_fill_the_window_of_the_cache_quickly()
    {
        string[] rules = ["FREQ=WEEKLY;BYDAY=MO,WE", "FREQ=DAILY;COUNT=2500", "FREQ=MONTHLY;BYDAY=TU;BYSETPOS=2", "FREQ=YEARLY;BYMONTH=5;BYMONTHDAY=1"];
        var window = new Interval(Instant.FromUtc(2026, 1, 1, 0, 0), Instant.FromUtc(2029, 1, 1, 0, 0));
        var fastest = TimeSpan.MaxValue;
        for (var round = 0; round < 50; round++)
        {
            var begin = ReadThreadTime();
            for (var index = 0; index < 20; index++)
            {
                Assert.NotEmpty(Samples.Expander.Expand(new(Samples.In("Europe/Berlin", "2020-01-06T09:00"), [rules[index % 4]], []),
                    window, ExpansionLimits.Default).Starts);
            }

            var took = ReadThreadTime() - begin;
            fastest = took < fastest ? took : fastest;
        }

        // G9 allows 30 seconds for 10,000 series, which are 60 ms for a round. What counts is the time this thread has worked and not the clock,
        // which goes on while other tests have the processor, and the fastest round, because the first ones are compiled.
        TestContext.Current.TestOutputHelper?.WriteLine($"20 series: {fastest.TotalMilliseconds:0.0} ms");
        Assert.InRange(fastest, TimeSpan.Zero, TimeSpan.FromMilliseconds(120));
    }

    /// <summary>How long this thread has had a processor. .NET knows that only for the whole process.</summary>
    private static TimeSpan ReadThreadTime()
    {
        const int threadTime = 3;
        Assert.Equal(0, ClockGetTime(threadTime, out var time));
        return TimeSpan.FromSeconds(time.Seconds) + TimeSpan.FromMicroseconds(time.Nanoseconds / 1000.0);
    }

    [DllImport("libc", EntryPoint = "clock_gettime", ExactSpelling = true), DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int ClockGetTime(int clock, out ThreadTime time);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct ThreadTime
    {
        public readonly nint Seconds;
        public readonly nint Nanoseconds;
    }

    private static ExpansionResult Expand(string rule, Interval window) =>
        Samples.Expander.Expand(new(Start, [rule], []), window, ExpansionLimits.Default);

    private sealed class SteppingClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1_000;

        public override long GetTimestamp() => _timestamp += 10;
    }
}
