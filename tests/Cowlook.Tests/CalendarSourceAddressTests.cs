using Cowlook.Core.Calendar;
using Cowlook.Server.Services.Groupware;
using Xunit;

namespace Cowlook.Tests;

public sealed class CalendarSourceAddressTests
{
    [Theory]
    [InlineData("webcal://calendar.example/a.ics", "https://calendar.example/a.ics")]
    [InlineData(" WEBCALS://calendar.example/a.ics ", "https://calendar.example/a.ics")]
    [InlineData("calendar.example/a.ics?key=1#top", "https://calendar.example/a.ics?key=1")]
    [InlineData("http://calendar.example/a.ics", "http://calendar.example/a.ics")]
    [InlineData("https://calendar.example:8443/a.ics", "https://calendar.example:8443/a.ics")]
    [InlineData("http://calendar.example:8080/a.ics", null)]
    [InlineData("https://ann:secret@calendar.example/a.ics", null)]
    [InlineData("file:///etc/passwd", null)]
    [InlineData("ftp://calendar.example/a.ics", null)]
    [InlineData("https://", null)]
    [InlineData("", null)]
    public void The_address_of_a_file_is_read(string text, string? expected) => Assert.Equal(expected, CalendarSourceAddress.Read(text, CalendarSourceKind.Web)?.AbsoluteUri);

    [Theory]
    [InlineData("cloud.example/remote.php/dav", "https://cloud.example/remote.php/dav")]
    [InlineData("https://cloud.example/dav?user=1", "https://cloud.example/dav")]
    [InlineData("http://localhost:5232/", "http://localhost:5232/")]
    [InlineData("http://cloud.example/dav", null)]
    public void The_address_of_a_server_needs_encryption(string text, string? expected) => Assert.Equal(expected, CalendarSourceAddress.Read(text, CalendarSourceKind.Server)?.AbsoluteUri);
}
