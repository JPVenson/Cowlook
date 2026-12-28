using System.Diagnostics;
using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;
using Cowlook.Providers.Dav.Zones;
using NodaTime;
using NodaTime.TimeZones;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

public sealed class TimeZoneTests
{
    /// <summary>A definition as Exchange writes it: a name that means nothing, and rules since 1601.</summary>
    private const string CustomDefinition =
        "BEGIN:VTIMEZONE\r\nTZID:Customized Time Zone\r\n"
        + "BEGIN:STANDARD\r\nDTSTART:16010101T030000\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0100\r\nRRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=10\r\nEND:STANDARD\r\n"
        + "BEGIN:DAYLIGHT\r\nDTSTART:16010101T020000\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nRRULE:FREQ=YEARLY;INTERVAL=1;BYDAY=-1SU;BYMONTH=3\r\nEND:DAYLIGHT\r\n"
        + "END:VTIMEZONE\r\n";

    [Theory]
    [InlineData("Europe/Berlin", "Europe/Berlin", ZoneSource.Tzdb)]
    [InlineData("europe/berlin", "Europe/Berlin", ZoneSource.Tzdb)]
    [InlineData("\"Europe/Berlin\"", "Europe/Berlin", ZoneSource.Tzdb)]
    [InlineData("Asia/Calcutta", "Asia/Calcutta", ZoneSource.Tzdb)]
    [InlineData("/freeassociation.sourceforge.net/Tzfile/Europe/Berlin", "Europe/Berlin", ZoneSource.Tzdb)]
    [InlineData("/mozilla.org/20070129_1/America/Argentina/Buenos_Aires", "America/Argentina/Buenos_Aires", ZoneSource.Tzdb)]
    [InlineData("W. Europe Standard Time", "Europe/Berlin", ZoneSource.WindowsName)]
    [InlineData("Eastern Standard Time", "America/New_York", ZoneSource.WindowsName)]
    [InlineData("Nepal Standard Time", "Asia/Kathmandu", ZoneSource.WindowsName)]
    [InlineData("(UTC+01:00) Amsterdam, Berlin", "UTC+01", ZoneSource.FixedOffsetFallback)]
    [InlineData("GMT-0330", "UTC-03:30", ZoneSource.FixedOffsetFallback)]
    [InlineData("Middle/Earth", "UTC", ZoneSource.FixedOffsetFallback)]
    [InlineData("UTC+19", "UTC", ZoneSource.FixedOffsetFallback)]
    [InlineData("GMT-99:99", "UTC", ZoneSource.FixedOffsetFallback)]
    public void Names_are_resolved_in_a_fixed_order(string name, string expected, ZoneSource source)
    {
        var resolution = Samples.Zones.Resolve(name, null);
        Assert.Equal((expected, source), (resolution.Zone.Id, resolution.Source));
    }

    [Fact]
    public void A_zone_that_only_the_object_knows_follows_its_own_rules()
    {
        var resolution = Samples.Zones.Resolve("Customized Time Zone", CustomDefinition);
        Assert.Equal(ZoneSource.EmbeddedDefinition, resolution.Source);
        AssertSameClock(DateTimeZoneProviders.Tzdb["Europe/Berlin"], resolution.Zone, 2000, 2060);
    }

    [Fact]
    public void A_series_in_such_a_zone_keeps_its_local_time_and_its_name()
    {
        var item = Samples.Parse(Samples.Calendar([.. CustomDefinition.TrimEnd().Split("\r\n"), "BEGIN:VEVENT", "UID:1",
            "DTSTART;TZID=Customized Time Zone:20270322T090000", "DTEND;TZID=Customized Time Zone:20270322T100000",
            "RRULE:FREQ=WEEKLY;COUNT=2", "END:VEVENT"]));
        Assert.Equal(["2027-03-22T09:00+01:00", "2027-03-29T09:00+02:00"],
            Samples.Occurrences.Build(item, Samples.Window(2027, 2028), ExpansionLimits.Default).Items.Select(o => Samples.Format(o.Start)));
        Assert.Equal("Customized Time Zone", item.Events.Single().Start.SourceZoneId);
        Assert.Equal(CalendarObjectMarks.None, item.Marks);
    }

    [Fact]
    public void Zones_made_to_keep_a_server_busy_are_given_up_quickly()
    {
        // Rules a clock never has, in as many observances and definitions as fit into a mail.
        var days = string.Join(',', Enumerable.Range(1, 53).Select(week => $"{week}SU,-{week}MO"));
        var zones = Enumerable.Range(1, 12).SelectMany(zone => Enumerable.Range(1, 48).SelectMany(rule => new[]
            {
                "BEGIN:STANDARD", $"DTSTART:19700101T{rule % 24:00}0000", "TZOFFSETFROM:+0200", "TZOFFSETTO:+0100",
                (rule % 3) switch { 0 => $"RRULE:FREQ=YEARLY;BYDAY={days};BYSETPOS=-1", 1 => "RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU", _ => "RRULE:FREQ=YEARLY;BYWEEKNO=53;BYYEARDAY=-1" },
                "END:STANDARD"
            }).Prepend($"TZID:Slow {zone}").Prepend("BEGIN:VTIMEZONE").Append("END:VTIMEZONE"));
        var events = Enumerable.Range(1, 12).SelectMany(zone => new[] { "BEGIN:VEVENT", $"UID:{zone}", $"DTSTART;TZID=Slow {zone}:20270322T090000", "END:VEVENT" });
        var text = Samples.Calendar([.. zones, .. events]);
        var watch = Stopwatch.StartNew();
        Assert.Equal(12, Samples.Parse(text).Events.Count());
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void An_unknown_zone_is_marked()
    {
        var item = Samples.Parse(Samples.Event("DTSTART;TZID=Middle/Earth:20270104T090000"));
        Assert.Equal(CalendarObjectMarks.ZoneFallback, item.Marks);
        Assert.Equal(Instant.FromUtc(2027, 1, 4, 9, 0), item.Events.Single().Start.Instant);
    }

    [Theory]
    [InlineData("BEGIN:VTIMEZONE\r\nTZID:X\r\nEND:VTIMEZONE\r\n")]
    [InlineData("BEGIN:VTIMEZONE\r\nTZID:X\r\nBEGIN:STANDARD\r\nTZOFFSETFROM:+0100\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n")]
    [InlineData("BEGIN:VTIMEZONE\r\nTZID:X\r\nBEGIN:STANDARD\r\nDTSTART:19700101T000000\r\nTZOFFSETFROM:+9900\r\nTZOFFSETTO:+0100\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n")]
    [InlineData("nonsense")]
    public void A_definition_that_defines_nothing_falls_back(string definition) =>
        Assert.Equal(ZoneSource.FixedOffsetFallback, Samples.Zones.Resolve("X", definition).Source);

    [Theory]
    [InlineData("FREQ=SECONDLY")]
    [InlineData("FREQ=MINUTELY;BYSECOND=1,2,3")]
    [InlineData("FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30")]
    [InlineData("FREQ=YEARLY;BYDAY=MO,TU,WE,TH,FR,SA,SU;BYHOUR=1,2,3,4,5,6,7,8;BYMINUTE=1,2,3,4,5,6,7,8,9")]
    public void A_hostile_definition_is_given_up_quickly(string rule)
    {
        var observances = string.Concat(Enumerable.Range(0, 400).Select(index =>
            $"BEGIN:STANDARD\r\nDTSTART:19700101T0000{index % 60:00}\r\nTZOFFSETFROM:+0100\r\nTZOFFSETTO:+0200\r\nRRULE:{rule}\r\nEND:STANDARD\r\n"));
        var watch = Stopwatch.StartNew();
        Samples.Zones.Resolve("Hostile", $"BEGIN:VTIMEZONE\r\nTZID:Hostile {rule}\r\n{observances}END:VTIMEZONE\r\n");
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(1.5));
    }

    [Fact]
    public void An_object_with_hundreds_of_definitions_is_read_quickly()
    {
        var zones = Enumerable.Range(0, 200).SelectMany(index => new[]
        {
            "BEGIN:VTIMEZONE", $"TZID:Z{index}", "BEGIN:STANDARD", $"DTSTART:1970{(index % 12) + 1:00}01T000000", "TZOFFSETFROM:+0100", "TZOFFSETTO:+0200",
            $"RRULE:FREQ=YEARLY;BYDAY=MO,TU,WE,TH,FR,SA,SU;BYHOUR=1,2,3,4,5,6;BYSECOND={index % 60}", "END:STANDARD", "END:VTIMEZONE"
        });
        var text = Samples.Calendar([.. zones, "BEGIN:VEVENT", "UID:1", "DTSTART:20270104T090000Z",
            .. Enumerable.Range(0, 200).Select(index => $"EXDATE;TZID=Z{index}:20270104T090000"), "RRULE:FREQ=DAILY", "END:VEVENT"]);
        var watch = Stopwatch.StartNew();
        var content = Samples.Parser.Parse(text, ParseLimits.Mail);
        Assert.Equal(CalendarObjectMarks.ZoneFallback, content.Marks);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void Every_zone_of_the_database_survives_as_a_definition()
    {
        var earliest = Instant.FromUtc(2026, 6, 15, 12, 0);
        foreach (var id in TzdbDateTimeZoneSource.Default.CanonicalIdMap.Values.Distinct())
        {
            var text = Samples.Zones.BuildVTimeZone(id, earliest);
            var document = ContentDocument.Read(text, ParseLimits.Stored, out var status);
            Assert.Equal(ParseStatus.Ok, status);
            var zone = EmbeddedZone.Read(document!.Root.Components.Single(), TimeProvider.System);
            Assert.NotNull(zone);
            Assert.True(text.Length < 12_000, $"{id}: {text.Length} characters");
            AssertSameClock(DateTimeZoneProviders.Tzdb[id], zone, 2026, 2050, id);
        }
    }

    [Fact]
    public void Common_zones_have_short_definitions()
    {
        var text = Samples.Zones.BuildVTimeZone("Europe/Berlin", Instant.FromUtc(2027, 1, 4, 8, 0));
        Assert.Contains("RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=-1SU\r\n", text, StringComparison.Ordinal);
        Assert.Contains("RRULE:FREQ=YEARLY;BYMONTH=10;BYDAY=-1SU\r\n", text, StringComparison.Ordinal);
        Assert.Contains("RRULE:FREQ=YEARLY;BYMONTH=3;BYDAY=2SU\r\n",
            Samples.Zones.BuildVTimeZone("America/New_York", Instant.FromUtc(2027, 1, 4, 8, 0)), StringComparison.Ordinal);
        Assert.DoesNotContain("DAYLIGHT", Samples.Zones.BuildVTimeZone("Asia/Kathmandu", Samples.Now), StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Samples.Zones.BuildVTimeZone("Middle/Earth", Samples.Now));
    }

    [Fact]
    public void Windows_names_are_found_for_graph()
    {
        Assert.Equal("W. Europe Standard Time", Samples.Zones.ToWindowsName("Europe/Berlin"));
        Assert.Equal("India Standard Time", Samples.Zones.ToWindowsName("Asia/Kolkata"));
        Assert.Null(Samples.Zones.ToWindowsName("Middle/Earth"));
        Assert.NotEmpty(Samples.Zones.DataVersion);
    }

    /// <summary>Compares both offsets around every change of either zone.</summary>
    private static void AssertSameClock(DateTimeZone expected, DateTimeZone actual, int fromYear, int toYear, string? id = null)
    {
        var window = Samples.Window(fromYear, toYear);
        var first = fromYear == 2026 ? Instant.FromUtc(2026, 6, 15, 12, 0) : window.Start;
        foreach (var change in new[] { expected, actual }
            .SelectMany(zone => zone.GetZoneIntervals(new Interval(first, window.End)))
            .Where(interval => interval.HasStart && interval.Start > first).Select(interval => interval.Start).Distinct())
        {
            foreach (var instant in new[] { change - Duration.FromSeconds(1), change, change + Duration.FromHours(1) })
            {
                Assert.True(expected.GetUtcOffset(instant) == actual.GetUtcOffset(instant),
                    $"{id ?? expected.Id} at {instant}: {expected.GetUtcOffset(instant)} is not {actual.GetUtcOffset(instant)}");
            }
        }
    }
}
