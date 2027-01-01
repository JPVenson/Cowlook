using Cowlook.Client.Core.Services;
using Xunit;

namespace Cowlook.Tests;

public sealed class ReplyMarkupTests
{
    [Theory]
    [InlineData("")]
    [InlineData("One line")]
    [InlineData("Hello,\n\nI am away  until <b> 4 & 5.\n- a\nGr\u00fc\u00dfe")]
    public void A_text_survives_the_way_into_the_editor_and_back(string text) => Assert.Equal(text, ReplyMarkup.ToText(ReplyMarkup.ToHtml(text)));

    [Theory]
    [InlineData("Hello<div>second</div><div><br></div><div>fourth</div>", "Hello\nsecond\n\nfourth")]
    [InlineData("<p>List:</p><ul><li>one</li><li><b>two</b></li></ul>end", "List:\n- one\n- two\nend")]
    [InlineData("a<br>b&nbsp;&amp;\n c", "a\nb & c")]
    [InlineData("<div><div>x</div></div><div>y</div>", "x\ny")]
    [InlineData(null, "")]
    public void Formatting_becomes_lines(string? html, string expected) => Assert.Equal(expected, ReplyMarkup.ToText(html));
}
