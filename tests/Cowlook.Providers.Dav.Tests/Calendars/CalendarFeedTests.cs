using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using Cowlook.Providers.Dav.Calendars;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

/// <summary>Files from the web become calendar objects that stand alone.</summary>
public sealed class CalendarFeedTests
{
    private const string Zone = """
        BEGIN:VTIMEZONE
        TZID:Village
        BEGIN:STANDARD
        DTSTART:19700101T000000
        TZOFFSETFROM:+0100
        TZOFFSETTO:+0100
        END:STANDARD
        END:VTIMEZONE
        """;

    [Fact]
    public void A_comma_that_ends_nothing_is_written_as_it_should_be()
    {
        var feed = Read("""
            BEGIN:VCALENDAR
            VERSION:2.0
            BEGIN:VEVENT
            UID:one
            DTSTART:20270105T090000Z
            SUMMARY;LANGUAGE=en:Lunch, with cake
            LOCATION:Harbour\, north; second floor
            DESCRIPTION:Correct\, as it is\nand more
            END:VEVENT
            END:VCALENDAR
            """);
        var raw = Assert.Single(feed.Items).Raw;
        Assert.Contains("SUMMARY;LANGUAGE=en:Lunch\\, with cake\r\n", raw, StringComparison.Ordinal);
        Assert.Contains("LOCATION:Harbour\\, north\\; second floor\r\n", raw, StringComparison.Ordinal);
        Assert.Contains("DESCRIPTION:Correct\\, as it is\\nand more\r\n", raw, StringComparison.Ordinal);
    }

    [Fact]
    public void Entries_are_split_by_their_uid_and_get_the_zones_they_use()
    {
        var feed = Read($"""
            BEGIN:VCALENDAR
            VERSION:2.0
            METHOD:PUBLISH
            X-WR-CALNAME:Village\, all
            X-APPLE-CALENDAR-COLOR:#0f6cbdff
            {Zone}
            BEGIN:VEVENT
            UID:series
            DTSTART;TZID=Village:20270104T090000
            DTEND;TZID=Village:20270104T100000
            RRULE:FREQ=WEEKLY
            SUMMARY:Choir
            END:VEVENT
            BEGIN:VEVENT
            UID:single
            DTSTART:20270105T090000Z
            SUMMARY:Fair
            END:VEVENT
            BEGIN:VEVENT
            UID:series
            RECURRENCE-ID;TZID=Village:20270111T090000
            DTSTART;TZID=Village:20270111T110000
            DTEND;TZID=Village:20270111T120000
            SUMMARY:Choir, later
            END:VEVENT
            BEGIN:VTODO
            UID:task
            SUMMARY:Not wanted
            END:VTODO
            END:VCALENDAR
            """);
        Assert.Equal(("Village, all", "#0F6CBD", 2), (feed.Name, feed.Color, feed.Items.Count));
        var series = Samples.Parser.Parse(feed.Items[0].Raw, ParseLimits.Stored);
        Assert.Equal((ParseStatus.Ok, "series", null, 2), (series.Status, series.Uid, series.Method, series.Items.Count));
        Assert.Contains("TZID:Village", feed.Items[0].Raw, StringComparison.Ordinal);
        Assert.DoesNotContain("VTIMEZONE", feed.Items[1].Raw, StringComparison.Ordinal);
    }

    [Fact]
    public void The_time_of_writing_changes_no_version_but_everything_else_does()
    {
        var before = Read(File("20261201T080000Z", "Fair"));
        var again = Read(File("20261202T080000Z", "Fair"));
        var changed = Read(File("20261202T080000Z", "Fun fair"));
        Assert.Equal((before.Items[0].Name, before.Items[0].Version), (again.Items[0].Name, again.Items[0].Version));
        Assert.Equal(before.Items[0].Name, changed.Items[0].Name);
        Assert.NotEqual(before.Items[0].Version, changed.Items[0].Version);

        static string File(string stamp, string title) => $"BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:a\nDTSTAMP:{stamp}\nDTSTART:20270105T090000Z\nSUMMARY:{title}\nEND:VEVENT\nEND:VCALENDAR\n";
    }

    [Fact]
    public void An_entry_without_a_uid_gets_one_that_stays()
    {
        const string file = "BEGIN:VCALENDAR\nBEGIN:VEVENT\nDTSTART:20270105T090000Z\nSUMMARY:Fair\nEND:VEVENT\nEND:VCALENDAR\n";
        var (one, two) = (Assert.Single(Read(file).Items), Assert.Single(Read(file).Items));
        Assert.Equal(one.Name, two.Name);
        Assert.False(string.IsNullOrEmpty(Samples.Parser.Parse(one.Raw, ParseLimits.Stored).Uid));
    }

    [Theory]
    [InlineData("<html><body>A calendar</body></html>")]
    [InlineData("")]
    [InlineData("BEGIN:VCARD\nFN:Ann\nEND:VCARD\n")]
    public void Anything_else_is_no_calendar(string text) => Assert.Equal(ProviderErrorKind.Rejected, Assert.Throws<ProviderException>(() => Read(text)).Kind);

    [Fact]
    public void An_empty_calendar_is_a_calendar() => Assert.Empty(Read("BEGIN:VCALENDAR\nVERSION:2.0\nEND:VCALENDAR\n").Items);

    [Fact]
    public void Too_many_entries_are_refused() => Assert.Equal(ProviderErrorKind.LimitExceeded, Assert.Throws<ProviderException>(() => Read(
        $"BEGIN:VCALENDAR\n{string.Concat(Enumerable.Range(0, 20_001).Select(index => $"BEGIN:VEVENT\nUID:{index}\nEND:VEVENT\n"))}END:VCALENDAR\n")).Kind);

    private static CalendarFeed Read(string text) => new CalendarFeedReader().Read(Encoding.UTF8.GetBytes(text));
}
