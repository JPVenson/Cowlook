using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

/// <summary>Messages without formatting, on their way into the editor and out of it.</summary>
public sealed class PlainTextConverterTests
{
    private static readonly IPlainTextConverter Converter = Services.Get<IPlainTextConverter>();

    [Theory]
    [InlineData("Hello")]
    [InlineData("one\ntwo\n\n\nfive")]
    [InlineData("  indented   and   wide")]
    [InlineData("a <b>b</b> & \"c\" &amp; 😀 ü")]
    [InlineData("Hello\n\n-- \nZoë")]
    [InlineData("On Monday Ann wrote:\n> first\n> > second\n>\n> third")]
    public void Text_survives_the_editor_unchanged(string text)
    {
        Assert.Equal(text, Converter.ToText(Converter.ToHtml(text)));
        Assert.Equal(text, Converter.ToText(Services.CleanOutgoing(Converter.ToHtml(text)).Html));
    }

    [Fact]
    public void Every_line_is_a_block_and_an_empty_one_can_be_clicked() =>
        Assert.Equal("<div>a &nbsp;b</div><div><br></div><div>c</div>", Converter.ToHtml("a  b\r\n\r\nc"));

    [Fact]
    public void Formatting_goes_and_quotes_get_their_marks()
    {
        const string Html = "<div>Hello <b>Ann</b>,</div><ul><li>one</li><li>two</li></ul><blockquote><div>first</div><blockquote><div>second</div></blockquote></blockquote>";
        var lines = Converter.ToText(Html).Split('\n');
        Assert.Contains("Hello Ann,", lines);
        Assert.Contains(lines, line => line.StartsWith("> ", StringComparison.Ordinal) && line.EndsWith("first", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Replace(" ", "", StringComparison.Ordinal) == ">>second");
        Assert.DoesNotContain(lines, line => line.Contains('<', StringComparison.Ordinal));
    }

    [Fact]
    public void The_original_below_an_answer_is_marked_once()
    {
        const string Html = "<div>Yes</div><div class=\"cowlook-quote\"><hr><p><b>From:</b> Ann<br></p><p>Shall we?</p></div>";
        var text = Converter.ToText(Html);
        Assert.StartsWith("Yes\n", text, StringComparison.Ordinal);
        Assert.Contains("\n> From: Ann\n>\n", text, StringComparison.Ordinal);
        Assert.EndsWith("\n> Shall we?", text, StringComparison.Ordinal);
        Assert.Equal(text, Converter.ToText(Converter.ToHtml(text)));
    }
}
