using System.Text;
using Cowlook.Server.Services.Mail;
using Xunit;

namespace Cowlook.Tests;

public sealed class PlainTextTests
{
    [Fact]
    public void Text_is_read_in_the_encodings_people_use()
    {
        Assert.Equal("Größe", PlainText.Decode(Encoding.UTF8.GetBytes("Größe")));
        Assert.Equal("Größe", PlainText.Decode([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("Größe")]));
        Assert.Equal("Größe", PlainText.Decode(Encoding.Latin1.GetBytes("Größe")));
        Assert.Equal("Größe", PlainText.Decode([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Größe")]));
        Assert.Equal("Größe", PlainText.Decode([.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes("Größe")]));

        // Cut in the middle of a character, as at the end of a long file.
        Assert.Equal("Gr", PlainText.Decode(Encoding.UTF8.GetBytes("Grö").AsSpan(0, 3)));
    }

    [Fact]
    public void Only_text_is_text()
    {
        Assert.True(PlainText.IsBinary([0x50, 0x4b, 3, 4, 0, 0]));
        Assert.False(PlainText.IsBinary("a\tb\r\n"u8));
        Assert.False(PlainText.IsBinary([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a")]));
    }

    [Theory]
    [InlineData("text/plain", "a", true)]
    [InlineData("TEXT/CSV", "a.bin", true)]
    [InlineData("text/html", "page.html", false)]
    [InlineData("application/json", "a", true)]
    [InlineData("application/octet-stream", "server.LOG", true)]
    [InlineData("application/octet-stream", "setup.exe", false)]
    [InlineData("application/pdf", "a.txt", false)]
    public void Files_that_can_be_read_are_recognised(string mediaType, string name, bool isText) => Assert.Equal(isText, PlainText.IsText(mediaType, name));
}
