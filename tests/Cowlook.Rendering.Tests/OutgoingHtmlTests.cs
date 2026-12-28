using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class OutgoingHtmlTests
{
    private static readonly OutgoingHtmlOptions Options = new()
    {
        PublicUrl = "https://mail.example/cowlook/",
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
    [InlineData("<script>x</script>")]
    [InlineData("<p onclick=x>y</p>")]
    [InlineData("<form>x</form>")]
    [InlineData("<a href='javascript:x'>y</a>")]
    [InlineData("<img src='file:///x'>")]
    public void What_cannot_be_sent_is_reported(string html) => Assert.True(Services.CleanOutgoing(html).WasReduced);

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
        Assert.Equal("<p>x</p>", result.Html);
    }

    [Fact]
    public void A_mistake_of_the_host_is_no_unsafe_text()
    {
        Assert.ThrowsAny<InvalidOperationException>(() => Services.CleanOutgoing("x", new() { PublicUrl = "/cowlook" }));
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
