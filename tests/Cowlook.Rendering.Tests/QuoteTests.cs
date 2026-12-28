using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class QuoteTests
{
    private static readonly InlineImage Logo = new("1.2", "logo@x", "image/png");

    private static readonly RenderInput Original = new(Services.Html("""
        <html><head><style>.x{color:red}</style></head><body bgcolor="#fafafa" style="margin:4px"><p class="x" id="y" onclick="z()">Hello <a href="http://x.example/">link</a></p>
        <img src="cid:logo@x" alt="Logo"><img src="http://t.example/a.png" alt="Photo"><img src="http://t.example/b.png"><script>alert(1)</script></body></html>
        """)) { InlineImages = [Logo] };

    [Fact]
    public void The_attached_original_stays_as_the_sender_wrote_it()
    {
        var quote = Quote(Original, new());
        var fragment = Frame.AssertHarmlessFragment(quote.Html, isOutgoing: true);
        Assert.Equal((RenderState.Ok, "cowlook-quote"), (quote.State, Assert.Single(fragment.Children).ClassName));
        Assert.Equal(".x{color: rgba(255, 0, 0, 1);}\n", fragment.QuerySelector("style")!.TextContent);
        Assert.Equal(("x", "y"), (fragment.QuerySelector("p")!.ClassName, fragment.QuerySelector("p")!.Id));
        Assert.Equal(["cid:logo@x", "http://t.example/a.png", "http://t.example/b.png"], fragment.QuerySelectorAll("img").Select(image => image.GetAttribute("src")));
        Assert.Equal([Logo], quote.InlineImages);

        // The body of the original has no place inside another message, so its appearance moves to an element.
        Assert.Contains("rgba(250, 250, 250, 1)", fragment.QuerySelector("div > div")!.GetAttribute("style"), StringComparison.Ordinal);
        Assert.DoesNotContain("data-cl", quote.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("target", quote.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_editor_gets_less()
    {
        var quote = Quote(Original, new() { Rendition = QuoteRendition.Editor, InlineImageUrl = image => "/api/v1/images/parts/42/" + image.PartId });
        var document = Frame.Parse(quote.Html);
        Assert.Empty(document.QuerySelectorAll("style, [id], [name], script, p[class]"));
        Assert.Equal("/api/v1/images/parts/42/1.2", Assert.Single(document.QuerySelectorAll("img")).GetAttribute("src"));
        Assert.Contains("Photo", document.Body!.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("t.example", quote.Html, StringComparison.Ordinal);
        Assert.Equal("_blank", document.QuerySelector("a")!.GetAttribute("target"));
    }

    [Fact]
    public void The_direction_of_the_original_is_kept() => Assert.Equal("<div class=\"cowlook-quote\"><div lang=\"ar\" dir=\"rtl\"><p>x</p></div></div>",
        Quote(new(Services.Html("<html dir=rtl lang=ar><body><p>x</p>")), new()).Html);

    [Fact]
    public void Nothing_in_the_editor_can_lie_over_the_page()
    {
        const string Overlay = "<div style='position:absolute;top:0;left:0;z-index:9999;width:100px'>x</div>";
        Assert.Equal("<div style=\"width: 100px;\">x</div>", Services.CleanOutgoing(Overlay).Html);
        Assert.Contains("<div style=\"width: 100px;\">", Quote(new(Services.Html(Overlay)), new() { Rendition = QuoteRendition.Editor }).Html, StringComparison.Ordinal);
        Assert.Contains("position: absolute;", Services.RenderHtml(Overlay).Html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_header_is_text_whatever_it_contains()
    {
        var quote = Quote(new(Services.Text("One\n> two")), new()
        {
            Header = [new("From", "\"<script>alert(1)</script>\" <a@x.example>"), new("Subject", "a\r\nb")]
        });
        var fragment = Frame.AssertHarmlessFragment(quote.Html, isOutgoing: true);
        Assert.Equal("From: \"<script>alert(1)</script>\" <a@x.example>Subject: a  b", fragment.QuerySelector("p")!.TextContent);
        Assert.Equal("> From: \"<script>alert(1)</script>\" <a@x.example>\n> Subject: a  b\n> \n> One\n>> two\n", quote.Text);
    }

    [Fact]
    public void An_original_the_pipeline_refuses_is_quoted_as_text()
    {
        var quote = Quote(new(Services.Html("<p>Words</p>" + string.Concat(Enumerable.Repeat("<div>", 1_000)))), new());
        Assert.Equal(RenderState.TooComplex, quote.State);
        Assert.Equal("Words", Frame.AssertHarmlessFragment(quote.Html, isOutgoing: true).TextContent);
        Assert.Equal("> Words\n", quote.Text);
    }

    [Fact]
    public void A_raw_message_can_be_quoted()
    {
        var quote = Services.Get<IQuoteRenderer>().RenderQuote(Services.Raw("Content-Type: text/html\n\n<p>Hi"), new());
        Assert.Equal(("<div class=\"cowlook-quote\"><p>Hi</p></div>", "> Hi\n"), (quote.Html, quote.Text));
    }

    [Fact]
    public void A_quote_of_a_quote_is_stable()
    {
        var first = Quote(Original, new() { Header = [new("From", "a")] });
        var again = Services.CleanOutgoing(first.Html);
        Assert.Equal(RenderState.Ok, again.State);
        Assert.NotNull(Frame.AssertHarmlessFragment(again.Html, isOutgoing: true).QuerySelector("div.cowlook-quote"));
    }

    private static RenderedQuote Quote(RenderInput input, QuoteOptions options) => Services.Get<IQuoteRenderer>().RenderQuote(input, options);
}
