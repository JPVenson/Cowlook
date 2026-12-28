using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class PlainTextTests
{
    [Fact]
    public void Markup_in_text_stays_text()
    {
        const string Text = "a <b>b</b> & <script>alert(1)</script> \"q\" 'r' &amp;";
        Assert.Equal(Text, Read(Text).Body!.TextContent);
        foreach (var attack in HostileMarkup.All)
        {
            var body = Services.RenderText(attack);
            Assert.Equal(RenderState.Ok, body.State);
            Assert.Empty(Frame.AssertHarmless(body.Html).Body!.QuerySelectorAll(":not(div, blockquote, a)"));
        }
    }

    [Fact]
    public void Lines_and_spaces_are_kept()
    {
        var block = Assert.Single(Read("one\r\n  two   three\n\n\nfour").Body!.Children);
        Assert.Equal("one\n  two   three\n\n\nfour", block.TextContent);
        Assert.Equal("white-space: pre-wrap; unicode-bidi: plaintext;", block.GetAttribute("style"));
    }

    [Fact]
    public void Quote_marks_become_nested_quotes()
    {
        var body = Read("new\n> first\n> > second\n>> second too\n> first again\nend").Body!;
        Assert.Equal(["new", "first", "second\nsecond too", "first again", "end"], body.QuerySelectorAll("div").Select(block => block.TextContent));
        Assert.Equal(2, body.QuerySelectorAll("blockquote").Length);
        Assert.Equal("second\nsecond too", body.QuerySelector("blockquote > blockquote > div")!.TextContent);
    }

    [Fact]
    public void Flowed_lines_are_joined()
    {
        // RFC 3676: a space at the end continues the line, one at the start was stuffed, and the mark of a signature stands alone.
        var body = Services.RenderText("This is \r\none line.\r\n next\r\n>quoted \r\n>text\r\n>> deeper \r\nhard\r\n-- \r\nsig \r\n", isFlowed: true);
        Assert.Equal(["This is one line.\nnext", "quoted text", "deeper ", "hard\n-- \nsig "],
            Frame.AssertHarmless(body.Html).QuerySelectorAll("div").Select(block => block.TextContent));
        Assert.Equal("This is one line.\nnext\n> quoted text\n>> deeper \nhard\n-- \nsig ", body.Text);
        Assert.Equal("\u65E5\u672C", Services.RenderText("\u65E5 \r\n\u672C", isFlowed: true, delSp: true).Text);
    }

    [Theory]
    [InlineData("see https://example.org/a?b=1&c=2.", "https://example.org/a?b=1&c=2")]
    [InlineData("(http://example.org/x)", "http://example.org/x")]
    [InlineData("http://example.org/x_(y)", "http://example.org/x_(y)")]
    [InlineData("<https://example.org/>", "https://example.org/")]
    [InlineData("\"HTTPS://example.org/a\"", "HTTPS://example.org/a")]
    [InlineData("mailto:info@example.org, please", "mailto:info@example.org")]
    [InlineData("two https://a.example/ https://b.example/", "https://a.example/|https://b.example/")]
    [InlineData("xhttp://example.org http:// javascript:alert(1) file:///x example.org www.example.org info@example.org", "")]
    public void Complete_addresses_become_links(string text, string expected)
    {
        var links = Read(text).QuerySelectorAll("a").ToArray();
        Assert.Equal(expected, string.Join('|', links.Select(link => link.TextContent)));
        Assert.All(links, link => Assert.Equal(link.TextContent, link.GetAttribute("href"), ignoreCase: true));
        Assert.Equal(text, Read(text).Body!.TextContent);
    }

    [Fact]
    public void Text_has_no_colours_of_its_own() => Assert.False(Services.RenderText("x\n> y http://example.org").HasOwnColours);

    [Fact]
    public void Html_becomes_readable_text()
    {
        Assert.Equal("Title\n\nOne\ntwo link (https://example.org/x)\n\n- a\n- b\n\n> quoted", Services.RenderHtml("""
            <html><head><title>T</title><style>p{color:red}</style></head><body><h1>Title</h1><p>One<br>two <a href="https://example.org/x">link</a></p>
            <ul><li>a</li><li>b</li></ul><script>alert(1)</script><blockquote>quoted</blockquote></body></html>
            """).Text);

        // Nested beyond what the converter accepts.
        Assert.Equal("first\nsecond", Services.RenderHtml("<p>first</p><style>x</style>" + string.Concat(Enumerable.Repeat("<div>", 10_000)) + "second").Text);
    }

    [Theory]
    [InlineData("Hello  there,\r\n\r\nhow   are you?", "Hello there, how are you?")]
    [InlineData("> old\n> words\nnew words", "new words")]
    [InlineData("> only\n> old", "only old")]
    [InlineData("\u202Eabc\u200B\u00AD\u0007def\u00A0\u200C\u00A0\u200C\u00A0ghi", "abcdef ghi")]
    [InlineData("\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645", "\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645")]
    [InlineData(" \n ", "")]
    public void A_preview_is_one_line(string text, string expected) =>
        Assert.Equal(expected, Services.Get<IMessageReader>().GetPreview(Services.Text(text)));

    [Fact]
    public void A_preview_of_html_has_no_markup_and_no_addresses()
    {
        var html = "<style>" + new string('x', 50_000) + "</style><h1>Big &amp; bold</h1><p>news <a href='http://x.example'>here</a></p><script>x</script>";
        Assert.Equal("Big & bold news here", Services.Get<IMessageReader>().GetPreview(Services.Html(html)));
        Assert.Equal("Big", Services.Get<IMessageReader>().GetPreview(Services.Html("<p>Big</p><a href=\"http://cut")));
    }

    [Fact]
    public void A_preview_ends_between_two_characters()
    {
        var preview = Services.Get<IMessageReader>().GetPreview(Services.Text("x" + string.Concat(Enumerable.Repeat("\U0001F600", 300))));
        Assert.Equal(RenderingLimits.MaxPreviewLength, preview.Length);
        Assert.False(char.IsHighSurrogate(preview[^1]));
        Assert.Equal(254, Services.Get<IMessageReader>().GetPreview(Services.Text(string.Concat(Enumerable.Repeat("\U0001F600", 300)))).Length);
    }

    [Fact]
    public void The_preview_of_a_message_skips_empty_parts() => Assert.Equal("Second", Services.Get<IMessageReader>().ReadPreview(Services.Raw("""
        Content-Type: multipart/mixed; boundary=b

        --b

         
        --b
        Content-Type: text/html

        <p>Second
        --b--
        """)));

    private static AngleSharp.Html.Dom.IHtmlDocument Read(string text) => Frame.AssertHarmless(Services.RenderText(text).Html);
}
