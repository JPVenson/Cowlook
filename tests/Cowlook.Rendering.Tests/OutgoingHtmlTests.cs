using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class OutgoingHtmlTests
{
    private static readonly OutgoingHtmlOptions Options = new()
    {
        PublicUrls = [new("https://mail.example/cowlook/"), new("https://post.example/")],
        ContentIdOf = address => address.Contains("/images/blobs/", StringComparison.Ordinal) ? "blob-" + address[^1] + "@cowlook" : null
    };

    [Fact]
    public void What_the_toolbar_produces_is_kept_and_nothing_is_reported()
    {
        var result = Services.CleanOutgoing("""
            <div style="font-family: Calibri, sans-serif; font-size: 11pt; color: rgb(192, 0, 0);">Text <b>b</b> <i>i</i> <u>u</u> <s>s</s></div>
            <ol start="2"><li>x</li></ol><blockquote style="margin-left: 40px">q</blockquote><table style="border-collapse: collapse"><tbody><tr><td style="border: 1px solid rgb(171, 171, 171); width: 120px">c</td></tr></tbody></table>
            <p><a href="https://example.org/" target="_blank" title="x">l</a><br></p><div class="cowlook-signature other" id="s1" data-x="1">me</div>
            """);
        Assert.Equal((RenderState.Ok, false), (result.State, result.WasReduced));
        var fragment = Frame.AssertHarmlessFragment(result.Html, isOutgoing: true);
        Assert.Contains("rgba(192, 0, 0, 1)", fragment.QuerySelector("div")!.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("cowlook-signature", fragment.QuerySelector("div[class]")!.ClassName);
        Assert.Empty(fragment.QuerySelectorAll("[id], [target], [data-x]"));
        Assert.Equal("2", fragment.QuerySelector("ol")!.GetAttribute("start"));
    }

    [Fact]
    public void Pictures_leave_only_their_description_where_there_is_no_place_for_them()
    {
        var result = Services.CleanOutgoing("""
            <p>a <img src="https://example.org/a.png" alt="Logo"><a href="https://example.org/"><img src="data:image/gif;base64,R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"></a></p>
            <p style="background: url(https://example.org/b.png); color: red">b <b>c</b></p>
            """, Options with { AllowsPictures = false });
        Assert.Equal((RenderState.Ok, true), (result.State, result.WasReduced));
        Assert.DoesNotContain("<img", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(".png", result.Html, StringComparison.Ordinal);
        Assert.Contains("a Logo", result.Html, StringComparison.Ordinal);
        Assert.Contains("<b>c</b>", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Dark_colours_are_taken_back()
    {
        var result = Services.CleanOutgoing("<p style=\"color: var(--darkColor_x, rgb(0, 0, 0)); background-color: var(--a, var(--b, #ffffff)) !important; border-color: var(--c)\">x</p>");
        Assert.Equal("<p style=\"color: rgba(0, 0, 0, 1); background-color: rgba(255, 255, 255, 1) !important;\">x</p>", result.Html);
    }

    [Fact]
    public void Addresses_of_cowlook_do_not_leave()
    {
        var result = Services.CleanOutgoing("""
            <img src="https://mail.example/cowlook/api/v1/images/blobs/1"><img src="/cowlook/api/v1/images/blobs/2" alt="two">
            <img src="https://mail.example/cowlook/api/v1/images/parts/7/1.2"><img src="https://mail.example/other/logo.png">
            <a href="https://mail.example/cowlook/mail/7">a</a><a href="https://MAIL.example/cowlook">b</a><a href="mail/7">c</a><a href="https://mail.example/cowlooks">d</a>
            <p style="background: url(https://mail.example/cowlook/api/v1/images/blobs/3)">e</p><p style="background: url(https://mail.example/cowlook/x)">f</p>
            """, Options);
        var fragment = Frame.AssertHarmlessFragment(result.Html, isOutgoing: true);
        Assert.Equal(["cid:blob-1@cowlook", "cid:blob-2@cowlook", null, "https://mail.example/other/logo.png"], fragment.QuerySelectorAll("img").Select(image => image.GetAttribute("src")));
        Assert.Equal([null, null, null, "https://mail.example/cowlooks"], fragment.QuerySelectorAll("a").Select(link => link.GetAttribute("href")));
        Assert.Equal(["blob-1@cowlook", "blob-2@cowlook", "blob-3@cowlook"], result.ContentIds);
        Assert.DoesNotContain("/cowlook/", result.Html, StringComparison.Ordinal);
        Assert.True(result.WasReduced);
    }

    [Theory]
    [InlineData("<script>x</script>", "<script>")]
    [InlineData("<p onclick=x>y</p>", "onclick")]
    [InlineData("<form>x</form>", "<form>")]
    [InlineData("<a href='javascript:x'>y</a>", "href")]
    [InlineData("<img src='file:///x'>", "src")]
    [InlineData("<style>@media (max-width: 600px) { p { color: red } }</style><p>x</p>", "@media")]
    [InlineData("<style>a:hover { color: red }</style><a href='https://example.org/'>x</a>", "a:hover")]
    [InlineData("<style>p { color: red</style><style>@import 'x';</style><p>x</p>", null)]
    public void What_cannot_be_sent_is_reported(string html, string? name)
    {
        var result = Services.CleanOutgoing(html);
        Assert.Equal((name is not null, name), (result.WasReduced, result.Removed is [var first, ..] ? first : null));
        Frame.AssertHarmlessFragment(result.Html, isOutgoing: true);
    }

    [Fact]
    public void Only_a_few_short_names_are_reported()
    {
        var result = Services.CleanOutgoing(string.Concat(Enumerable.Range(0, 40).Select(index => $"<p onx{index}=1>x</p>")) + $"<p on{new string('y', 100)}=1>x</p><script></script><script></script>");
        Assert.Equal((12, 12), (result.Removed.Count, result.Removed.Distinct().Count()));
        Assert.All(result.Removed, name => Assert.InRange(name.Length, 1, 40));
    }

    [Fact]
    public void An_address_in_a_style_survives_a_second_pass()
    {
        var result = Services.CleanOutgoing("<p style=\"background: url(&quot;http://x.example/a'b(c).png&quot;)\">x</p>");
        Assert.Contains("http://x.example/a%27b%28c%29.png", result.Html, StringComparison.Ordinal);
        Assert.Equal(result.Html, Services.CleanOutgoing(result.Html).Html);
    }

    [Fact]
    public void Style_elements_are_no_part_of_a_draft()
    {
        var result = Services.CleanOutgoing("<style>p{color:red}</style><p>x</p>");
        Assert.Equal(("<p style=\"color: rgba(255, 0, 0, 1);\">x</p>", false), (result.Html, result.WasReduced));
        Assert.Equal(result.Html, Services.CleanOutgoing(result.Html).Html);
    }

    /// <summary>As a browser decides it: importance, then the element itself, then weight, then order.</summary>
    [Theory]
    [InlineData("p { color: red } .a { color: lime } p { color: blue }", "<p class=a>x</p>", "color: rgba(0, 255, 0, 1);")]
    [InlineData("p { color: red } p { color: blue }", "<p>x</p>", "color: rgba(0, 0, 255, 1);")]
    [InlineData("#a { color: red } .b.b { color: blue }", "<p id=a class=b>x</p>", "color: rgba(255, 0, 0, 1);")]
    [InlineData("p { color: red }", "<p style='color: blue'>x</p>", "color: rgba(0, 0, 255, 1);")]
    [InlineData("p { color: red !important }", "<p style='color: blue'>x</p>", "color: rgba(255, 0, 0, 1) !important;")]
    [InlineData("h1, p.a, div > p { text-align: center }", "<p class=a>x</p>", "text-align: center;")]
    [InlineData("p { padding-left: 1px } p { padding: 5px }", "<p>x</p>", "padding: 5px;")]
    public void Rules_of_a_style_element_go_to_their_elements(string css, string html, string style)
    {
        var result = Services.CleanOutgoing($"<style>{css}</style>{html}");
        Assert.Equal((style, false), (Frame.AssertHarmlessFragment(result.Html, isOutgoing: true).QuerySelector("p")!.GetAttribute("style"), result.WasReduced));
    }

    [Fact]
    public void A_whole_page_keeps_the_look_of_its_body()
    {
        var result = Services.CleanOutgoing("<!doctype html><html><head><title>Letter</title><style>body { font-family: Georgia; } td { padding: 4px }</style></head><body><table><tr><td>x</td></tr></table></body></html>");
        Assert.Equal("<div style=\"font-family: Georgia;\"><table><tbody><tr><td style=\"padding: 4px;\">x</td></tr></tbody></table></div>", result.Html);
        Assert.Equal(["<title>"], result.Removed);
    }

    [Fact]
    public void Rules_do_not_reach_what_somebody_else_has_written()
    {
        var result = Services.CleanOutgoing("<style>p { color: red }</style><p>mine</p><div class=\"cowlook-quote\"><style>p { color: blue }</style><p>theirs</p></div>");
        var paragraphs = Frame.AssertHarmlessFragment(result.Html, isOutgoing: true).QuerySelectorAll("p").Select(element => element.GetAttribute("style"));
        Assert.Equal(["color: rgba(255, 0, 0, 1);", "color: rgba(0, 0, 255, 1);"], paragraphs);
    }

    [Fact]
    public void Dangerous_rules_stay_as_harmless_as_dangerous_styles()
    {
        var result = Services.CleanOutgoing("<style>p { background: url(javascript:x); position: fixed; behavior: url(x.htc); width: expression(1) } p[style] { color: red } </style><p>x</p>");
        Frame.AssertHarmlessFragment(result.Html, isOutgoing: true);
        Assert.DoesNotContain("fixed", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void Too_many_rules_for_a_large_text_are_left_out_and_not_waited_for()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var result = Services.CleanOutgoing($"<style>{string.Concat(Enumerable.Range(0, 4000).Select(index => $".c{index} p {{ color: red }}"))}</style>{string.Concat(Enumerable.Repeat("<p>x</p>", 20_000))}");
        Assert.Equal((RenderState.Ok, true, "<style>"), (result.State, result.WasReduced, result.Removed[0]));
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void A_mistake_of_the_host_is_no_unsafe_text()
    {
        Assert.ThrowsAny<InvalidOperationException>(() => Services.CleanOutgoing("x", new() { PublicUrls = [new("/cowlook", UriKind.Relative)] }));
        Assert.ThrowsAny<InvalidOperationException>(() => Services.CleanOutgoing("<img src=x>", new() { ContentIdOf = _ => throw new FormatException() }));
    }

    [Fact]
    public void An_excess_is_refused_instead_of_cut()
    {
        Assert.Equal((RenderState.TooLarge, ""), Summary(Services.CleanOutgoing(new string('x', RenderingLimits.MaxHtmlBytes + 1))));
        Assert.Equal((RenderState.TooComplex, ""), Summary(Services.CleanOutgoing(string.Concat(Enumerable.Repeat("<div>", 300)))));

        static (RenderState, string) Summary(OutgoingHtml result) => (result.State, result.Html);
    }
}
