using Cowlook.Contracts;
using Xunit;

namespace Cowlook.Tests;

public sealed class MessageSizeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(56)]
    [InlineData(57)]
    [InlineData(58)]
    [InlineData(100_000)]
    public void A_file_takes_what_it_takes_when_it_travels(int size)
    {
        var sent = Convert.ToBase64String(new byte[size], Base64FormattingOptions.InsertLineBreaks).Length + (size == 0 ? 0 : 2);
        Assert.Equal((sent, sent + 5), (MessageSize.OfFile(size), MessageSize.Of("Hello", [size])));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(77, 0)]
    [InlineData(78, 57)]
    [InlineData(104_857_600, 76_626_696)]
    public void What_is_left_is_told_as_the_size_of_a_file(long room, long expected)
    {
        Assert.Equal(expected, MessageSize.FileFor(room));
        Assert.True(expected == 0 || MessageSize.OfFile(expected) <= room);
    }
}
