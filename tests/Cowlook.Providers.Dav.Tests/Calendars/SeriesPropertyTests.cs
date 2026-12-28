using Cowlook.Core.Calendar;
using NodaTime;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

/// <summary>No edit of a series loses or doubles an occurrence, whatever the rule and the zone.</summary>
public sealed class SeriesPropertyTests
{
    private static readonly string[] Zones = ["Europe/Berlin", "America/New_York", "Australia/Lord_Howe", "Asia/Kathmandu", "utc", "floating", "date"];

    private static readonly string[] Rules =
    [
        "FREQ=DAILY", "FREQ=DAILY;INTERVAL=3", "FREQ=WEEKLY", "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE,SU;WKST=SU", "FREQ=WEEKLY;INTERVAL=2;BYDAY=TU,SU;WKST=MO",
        "FREQ=MONTHLY", "FREQ=MONTHLY;BYDAY=2TU,-1FR", "FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1,3", "FREQ=MONTHLY;INTERVAL=2;BYMONTHDAY=-1,15",
        "FREQ=YEARLY;BYMONTH=3,10;BYDAY=SU;BYSETPOS=-1", "FREQ=DAILY;BYMONTH=3,4;BYDAY=SA,SU"
    ];

    [Fact]
    public void Every_edit_keeps_exactly_the_right_occurrences()
    {
        var random = new Random(2027);
        for (var round = 0; round < 1_500; round++)
        {
            var text = CreateSeries(random);
            var before = Build(text);
            if (before.Count < 3)
            {
                continue;
            }

            var index = random.Next(1, before.Count);
            var key = before[index].Key!;
            var description = $"Round {round}, {key} of\n{text}";
            var expected = before.OrderBy(item => item.Key, StringComparer.Ordinal).ToList();
            var first = Samples.Parse(text).Main!.AnchorStart!;
            var isFirst = key == OccurrenceKey.Format(first);

            var deleted = Samples.Editor.DeleteOccurrence(text, key, Samples.Context)!;
            AssertSame(expected.Where(item => item.Key != key), Build(deleted), "delete: " + description);

            var changed = Samples.Editor.UpdateEventOccurrence(text, key, new() { Title = "changed" }, Samples.Context);
            AssertSame(expected, Build(changed), "change: " + description);
            Assert.Equal("changed", Build(changed).Single(item => item.Key == key).Item.Title);
            if (isFirst)
            {
                continue;
            }

            var truncated = Samples.Editor.TruncateSeries(text, key, Samples.Context);
            var kept = expected.Where(item => string.CompareOrdinal(item.Key, key) < 0).ToList();
            AssertSame(kept, truncated is null ? [] : Build(truncated), "truncate: " + description);

            var split = Samples.Editor.SplitEventSeries(text, key, "new", new() { Title = "following" }, ExceptionHandling.Fail, Samples.Context);
            var following = Build(split.Following);
            AssertSame(kept, Build(split.Original), "original: " + description);

            // The chosen occurrence follows the new series, even if it was moved before.
            Assert.Equal(expected.Where(item => string.CompareOrdinal(item.Key, key) >= 0).Select(item => item.Key),
                following.Select(item => item.Key).Order(StringComparer.Ordinal));
            Assert.Equal("following", following.Single(item => item.Key == key).Item.Title);
        }
    }

    [Fact]
    public void A_shift_moves_every_occurrence_by_the_same_time_of_day()
    {
        var random = new Random(28);
        for (var round = 0; round < 500; round++)
        {
            var text = CreateSeries(random);
            var before = Build(text);
            if (Samples.Parse(text).Main is not CalendarEvent { Start.Kind: not TimeKind.Date } main || main.Start.Local.Hour > 20)
            {
                continue;
            }

            var start = main.Start.WithLocal(main.Start.Nominal.PlusMinutes(75));
            var shifted = Samples.Editor.UpdateEvent(text, new() { Times = (start, start.Plus(Period.FromHours(1))) }, ExceptionHandling.Shift, Samples.Context);
            var after = Build(shifted);
            Assert.True(before.Count == after.Count, $"Round {round}: {before.Count} became {after.Count} in\n{text}\n{shifted}");
            foreach (var (old, current) in before.Zip(after).Where(pair => pair.First.Start.Local.Hour is > 4 and < 21))
            {
                Assert.Equal(old.Start.Local.PlusMinutes(75), current.Start.Local);
            }
        }
    }

    private static string CreateSeries(Random random)
    {
        var zone = Zones[random.Next(Zones.Length)];
        var local = new LocalDateTime(2027, random.Next(1, 5), random.Next(1, 29), random.Next(0, 24), random.Next(4) * 15);
        string Time(string name, LocalDateTime value) => zone switch
        {
            "date" => $"{name};VALUE=DATE:{value:uuuuMMdd}",
            "utc" => $"{name}:{value:uuuuMMdd'T'HHmmss}Z",
            "floating" => $"{name}:{value:uuuuMMdd'T'HHmmss}",
            _ => $"{name};TZID={zone}:{value:uuuuMMdd'T'HHmmss}"
        };
        var end = random.Next(3) switch
        {
            0 => $"RRULE:{Rules[random.Next(Rules.Length)]};COUNT={random.Next(4, 60)}",
            1 => $"RRULE:{Rules[random.Next(Rules.Length)]};UNTIL=2027{random.Next(6, 13):00}{random.Next(1, 29):00}" + (zone == "date" ? "" : "T120000Z"),
            _ => $"RRULE:{Rules[random.Next(Rules.Length)]}"
        };
        var text = Samples.Event(Time("DTSTART", local), random.Next(2) == 0 && zone != "date" ? "DURATION:PT1H" : Time("DTEND", local.PlusHours(zone == "date" ? 24 : 1)), end);

        // Some occurrences are deleted, some moved.
        foreach (var item in Build(text).Where(_ => random.Next(12) == 0).Take(6).ToList())
        {
            if (random.Next(2) == 0)
            {
                text = Samples.Editor.DeleteOccurrence(text, item.Key!, Samples.Context) ?? text;
            }
            else
            {
                var moved = item.Start.WithLocal(item.Start.Local.PlusDays(1));
                text = Samples.Editor.UpdateEventOccurrence(text, item.Key!, new() { Title = "moved", Times = (moved, moved.WithLocal(moved.Local.PlusDays(1))) }, Samples.Context);
            }
        }

        return text;
    }

    /// <summary>All occurrences of about two years, so that the edges of the window do not matter for the keys compared.</summary>
    private static List<Occurrence> Build(string text) => [.. Samples.Occurrences.Build(Samples.Parse(text),
        new(Instant.FromUtc(2026, 6, 1, 0, 0), Instant.FromUtc(2028, 6, 1, 0, 0)), ExpansionLimits.Default).Items];

    private static void AssertSame(IEnumerable<Occurrence> expected, IEnumerable<Occurrence> actual, string description)
    {
        static List<string> Describe(IEnumerable<Occurrence> items) => [.. items.Select(item => $"{item.Key} {Samples.Format(item.Start)} {Samples.Format(item.End)}").Order(StringComparer.Ordinal)];
        var (left, right) = (Describe(expected), Describe(actual));
        Assert.True(left.SequenceEqual(right), $"{description}\nmissing: {string.Join(" | ", left.Except(right).Take(3))}\ntoo much: {string.Join(" | ", right.Except(left).Take(3))}");
    }
}
