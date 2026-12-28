using System.Text;
using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class LetterheadTests
{
    [Fact]
    public void Encoded_and_odd_fields_are_read()
    {
        var letter = Read("From: =?utf-8?B?SsO2cmc=?= <joerg@example.org>\r\nTo: ann@example.org,\r\n  \"Carter, Ben\" <ben@example.org>\r\nSubject: =?iso-8859-1?Q?Gr=FC=DFe?=\r\n aus Kiel\r\nDate: Tue, 1 Dec 2026 10:00:00 +0200\r\nTo: second@example.org\r\n\r\nHi");
        Assert.Equal(new("Jörg", "joerg@example.org"), letter.From);
        Assert.Equal([new(null, "ann@example.org"), new("Carter, Ben", "ben@example.org")], letter.To.Take(2));
        Assert.DoesNotContain(letter.To, person => person.Address == "second@example.org");
        Assert.Equal(("Grüße aus Kiel", new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero)), (letter.Subject, letter.Date!.Value.ToUniversalTime()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n\r\n")]
    [InlineData("This is a letter without any header")]
    [InlineData("\0\u0001\u0002")]
    [InlineData("From: \r\nTo: \r\nSubject:  \r\nDate: yesterday\r\n\r\n")]
    public void Something_that_is_no_message_says_nothing(string text)
    {
        var letter = Read(text);
        Assert.Equal((null, 0, 0, null, null), (letter.From, letter.To.Count, letter.Cc.Count, letter.Subject, letter.Date));
    }

    [Fact]
    public void A_header_without_end_has_a_limit()
    {
        Assert.InRange(Read($"Subject: {new string('x', 100_000)}\r\n\r\n").Subject!.Length, 1, 998);
        Assert.InRange(Read($"To: {string.Join(", ", Enumerable.Range(0, 3_000).Select(number => $"a{number}@example.org"))}\r\n\r\n").To.Count, 1, 500);
        Assert.Null(Read($"Subject: {new string('x', 1 << 20)}").From);
    }

    private static MessageLetterhead Read(string text) => Services.Get<IMessageReader>().ReadLetterhead(new MemoryStream(Encoding.Latin1.GetBytes(text)));
}
