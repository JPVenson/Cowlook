using System.Text;
using Cowlook.Providers.Dav.Calendars;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Calendars;

public sealed class CalendarFileTests
{
    [Fact]
    public async Task Objects_become_one_calendar_that_can_be_read_again()
    {
        const string Zone = "BEGIN:VTIMEZONE\r\nTZID:Europe/Berlin\r\nBEGIN:STANDARD\r\nDTSTART:19701025T030000\r\nTZOFFSETFROM:+0200\r\nTZOFFSETTO:+0100\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\n";
        string[] objects =
        [
            Calendar(Zone + "BEGIN:VEVENT\r\nUID:1\r\nDTSTART;TZID=Europe/Berlin:20270104T090000\r\nSUMMARY:Größe\\, folded\r\n  here\r\nEND:VEVENT\r\n"),
            Calendar(Zone + "BEGIN:VEVENT\r\nUID:2\r\nDTSTART;TZID=Europe/Berlin:20270105T090000\r\nRRULE:FREQ=DAILY\r\nEND:VEVENT\r\nBEGIN:VEVENT\r\nUID:2\r\nRECURRENCE-ID;TZID=Europe/Berlin:20270106T090000\r\nDTSTART;TZID=Europe/Berlin:20270106T100000\r\nEND:VEVENT\r\n"),
            "nonsense",
            Calendar("BEGIN:VTODO\r\nUID:3\r\nSUMMARY:Task\r\nEND:VTODO\r\n")
        ];
        using var target = new MemoryStream();
        var left = new List<string>();
        Assert.Equal(3, await new CalendarFileWriter().WriteAsync(target, "Work; and\nmore", objects.ToAsyncEnumerable(), raw =>
        {
            left.Add(raw);
            return Task.CompletedTask;
        }, TestContext.Current.CancellationToken));
        Assert.Equal("nonsense", Assert.Single(left));
        var text = Encoding.UTF8.GetString(target.ToArray());
        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:", text, StringComparison.Ordinal);
        Assert.Contains("X-WR-CALNAME:Work\\; and\\nmore\r\n", text, StringComparison.Ordinal);
        Assert.Contains("SUMMARY:Größe\\, folded\r\n  here\r\n", text, StringComparison.Ordinal);
        Assert.Contains("BEGIN:VTODO\r\nUID:3", text, StringComparison.Ordinal);
        Assert.Equal(2, text.Split("BEGIN:VTIMEZONE").Length);
        Assert.EndsWith("END:VCALENDAR\r\n", text, StringComparison.Ordinal);

        var read = new CalendarFeedReader().Read(target.ToArray());
        Assert.Equal(("Work; and\nmore", 2), (read.Name, read.Items.Count));
        Assert.All(read.Items, item => Assert.Contains("BEGIN:VTIMEZONE", item.Raw, StringComparison.Ordinal));
    }

    private static string Calendar(string content) => $"BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//x//\r\nMETHOD:PUBLISH\r\n{content}END:VCALENDAR\r\n";
}
