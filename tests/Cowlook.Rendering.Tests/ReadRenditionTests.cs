using AngleSharp.Dom;
using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class ReadRenditionTests
{
    [Fact]
    public void Common_formatting_survives()
    {
        var document = Read("""
            <html lang="de"><head><style type="text/css">.big { font-size: 20px } @media (max-width: 600px) { .w { width: 100% !important } }</style></head>
            <body dir="ltr"><h1 class="big">Title</h1><p align="center" style="margin: 0 auto; padding: 4px; text-decoration: underline">a <b>b</b> <i>c</i></p>
            <table width="600" cellpadding="0"><tr><td colspan="2" valign="top" style="border-radius: 4px; width: calc(100% - 10px)">cell</td></tr></table>
            <ul><li>one</li></ul><pre>  kept
              space</pre></body></html>
            """);
        Assert.Equal("de", document.DocumentElement.GetAttribute("lang"));
        Assert.Equal("big", document.QuerySelector("h1")!.ClassName);
        Assert.Equal("margin: 0 auto; padding: 4px; text-decoration: underline;", document.QuerySelector("p")!.GetAttribute("style"));
        Assert.Equal(("600", "0"), (document.QuerySelector("table")!.GetAttribute("width"), document.QuerySelector("table")!.GetAttribute("cellpadding")));
        Assert.Contains("width: calc(100% - 10px);", document.QuerySelector("td")!.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Contains("  kept\n", document.QuerySelector("pre")!.TextContent, StringComparison.Ordinal);
        Assert.Equal(".big{font-size: 20px;}\n@media (max-width: 600px){.w{width: 100% !important;}\n}\n", SenderStyle(document));
    }

    [Fact]
    public void Common_selectors_survive()
    {
        const string Selectors = "li:nth-child(2n-1), li:nth-child(2n+1), li:nth-child(odd), a[href^=\"x\"], #a > .b + p ~ td, p:not(.x), *";
        Assert.StartsWith("li:nth-child(2n-1), li:nth-child(2n+1), li:nth-child(", SenderStyle(Read($"<style>{Selectors}{{margin:0}}</style><p>x"))
            .Replace(",li", ", li", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_loses_its_controls_and_keeps_its_content()
    {
        var document = Read("<form action='http://x.example'><p>Text</p><input name=a><button>Press</button><select><option>o</select></form>");
        Assert.Equal("Text", document.QuerySelector("p")!.TextContent);
        Assert.Equal("TextPress", document.Body!.TextContent);
        Assert.Empty(document.QuerySelectorAll("form, input, button, select"));
    }

    [Fact]
    public void A_background_keeps_its_repetition_and_a_plain_colour_stays_short()
    {
        var document = Read("<p style='background:#abc'>x</p><p style='background:url(http://x.example/a) no-repeat, url(http://x.example/b) repeat-x'>y</p>");
        var styles = document.QuerySelectorAll("p").Select(element => element.GetAttribute("style")!).ToArray();
        Assert.Equal("background: rgba(170, 187, 204, 1);", styles[0]);
        Assert.Contains("background-image: var(--cl-u-1, none), var(--cl-u-2, none);", styles[1], StringComparison.Ordinal);
        Assert.Contains("background-repeat: no-repeat, repeat-x;", styles[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_background_address_may_contain_quotes_and_parentheses() =>
        Assert.Equal("http://x.example/logo%20%281%29%27s.png",
            Assert.Single(Services.RenderHtml("<p style=\"background: url(&quot;http://x.example/logo (1)'s.png&quot;)\">x</p>").RemoteContent.References).Target);

    [Theory]
    [InlineData("https://Example.ORG/a%20b?x=1&y=2#z", "https://example.org/a%20b?x=1&y=2#z")]
    [InlineData("http://bücher.example/ü", "http://xn--bcher-kva.example/%C3%BC")]
    [InlineData("  https://example.org\n/path  ", "https://example.org/path")]
    [InlineData("mailto:info@example.org?subject=Hello World", "mailto:info@example.org?subject=Hello%20World")]
    [InlineData("tel:+49 30 123", "tel:+49%2030%20123")]
    [InlineData("https://example.org:8443/", "https://example.org:8443/")]
    [InlineData("http://[2001:db8::1]/", "http://[2001:db8::1]/")]
    public void A_link_is_written_again_and_opens_a_new_window(string address, string expected)
    {
        var link = Read($"<a href=\"{address}\" target=_self rel=opener title='Harmless'>x</a>").QuerySelector("a")!;
        Assert.Equal(expected, link.GetAttribute("href"));
        Assert.Equal(("_blank", "noopener noreferrer"), (link.GetAttribute("target"), link.GetAttribute("rel")));

        // The sender does not get to say where a link leads.
        Assert.Equal(expected, link.GetAttribute("title"));
    }

    [Theory]
    [InlineData("<a href=\"MAILTO:info@example.org?subject=A&amp;body=B&quot;\">x</a><a href=\"https://example.org/\">y</a>")]
    public void A_link_to_a_mail_address_can_lead_to_the_host(string html)
    {
        var body = Services.Get<IMessageRenderer>().RenderBody(new(Services.Html(html)), Services.Blocked with { MailLink = link => $"https://mail.example/write?link={Uri.EscapeDataString(link)}" });
        var links = Frame.AssertHarmless(body.Html).QuerySelectorAll("a").ToArray();
        Assert.Equal("https://mail.example/write?link=mailto%3Ainfo%40example.org%3Fsubject%3DA%26body%3DB%2522", links[0].GetAttribute("href"));
        Assert.Equal(("mailto:info@example.org?subject=A&body=B%22", "_blank", "noopener noreferrer"), (links[0].GetAttribute("title"), links[0].GetAttribute("target"), links[0].GetAttribute("rel")));
        Assert.Equal("https://example.org/", links[1].GetAttribute("href"));
        Assert.DoesNotContain("mail.example", body.Text, StringComparison.Ordinal);
        Assert.Empty(body.LinkWarnings);
    }

    [Fact]
    public void A_suspicious_link_can_lead_to_a_question_first()
    {
        var body = Services.Get<IMessageRenderer>().RenderBody(new(Services.Html("<a href='https://evil.example/x?a=1&amp;b=2'>https://bank.example/</a><a href='https://example.org/'>plain</a>")),
            Services.Blocked with { WarnedLink = (address, shown, reason) => $"https://mail.example/leave?{Uri.EscapeDataString($"{address}|{shown}|{reason}")}" });
        var links = Frame.AssertHarmless(body.Html).QuerySelectorAll("a").ToArray();
        Assert.Equal("https://evil.example/x?a=1&b=2|https://bank.example/|TextHostMismatch", Uri.UnescapeDataString(links[0].GetAttribute("href")!.Split('?', 2)[1]));
        Assert.Equal(("https://evil.example/x?a=1&b=2", "_blank", "1"), (links[0].GetAttribute("title"), links[0].GetAttribute("target"), links[0].GetAttribute("data-cl-w")));
        Assert.Equal("https://example.org/", links[1].GetAttribute("href"));
        Assert.Equal("evil.example", Assert.Single(body.LinkWarnings).Host);
    }

    [Fact]
    public void A_link_inside_the_document_stays_in_the_frame()
    {
        var document = Read("<a href='#part'>x</a><a name=part>y</a>");
        var link = document.QuerySelector("a[href]")!;
        Assert.Equal(("#part", "_self"), (link.GetAttribute("href"), link.GetAttribute("target")));
        Assert.Equal("part", document.QuerySelector("a[name]")!.GetAttribute("name"));
    }

    [Fact]
    public void A_relative_address_needs_a_base()
    {
        Assert.Null(Read("<a href=page>x</a>").QuerySelector("a")!.GetAttribute("href"));
        var body = Services.RenderHtml("<base href='https://news.example/today/'><a href=page>x</a><img src=../logo.png width=9 height=9>");
        Assert.Equal("https://news.example/today/page", Frame.AssertHarmless(body.Html).QuerySelector("a")!.GetAttribute("href"));
        Assert.Equal("https://news.example/logo.png", Assert.Single(body.RemoteContent.References).Target);
    }

    [Fact]
    public void Remote_content_is_blocked_and_named()
    {
        var body = Services.RenderHtml("""
            <style>.hero{background:url('http://cdn.example/hero.jpg')}</style>
            <table background="http://img.example/bg.gif"><tr><td style="background-image:url(https://cdn.example/cell.png)">
            <img src="https://img.example/a.png" alt="A"><img src="https://img.example/a.png"><img src="https://img.example/b.png"></td></tr></table>
            """);
        var document = Frame.AssertHarmless(body.Html);
        Assert.True(body.RemoteContent.IsBlocked);
        Assert.Equal(["cdn.example", "img.example"], body.RemoteContent.Hosts);
        Assert.Equal(
            [
                (1, RemoteReferenceKind.Background, "http://cdn.example/hero.jpg"), (2, RemoteReferenceKind.Background, "http://img.example/bg.gif"),
                (3, RemoteReferenceKind.Background, "https://cdn.example/cell.png"), (4, RemoteReferenceKind.Image, "https://img.example/a.png"),
                (5, RemoteReferenceKind.Image, "https://img.example/b.png")
            ],
            body.RemoteContent.References.Select(reference => (reference.Index, reference.Kind, reference.Target)));
        Assert.Equal(["4", "4", "5"], document.QuerySelectorAll("img").Select(image => image.GetAttribute("data-cl-r")));
        Assert.All(document.QuerySelectorAll("img"), image => Assert.False(image.HasAttribute("src")));
        Assert.Equal("2", document.QuerySelector("table")!.GetAttribute("data-cl-b"));
        Assert.DoesNotContain("img.example", body.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("cdn.example", body.Html, StringComparison.Ordinal);
        Assert.False(document.DocumentElement.HasAttribute("data-cl-images"));
    }

    [Fact]
    public void Permitted_remote_content_gets_the_addresses_of_the_host()
    {
        var body = Services.RenderHtml("<p style='background:url(http://a.example/1)'><img src=http://b.example/2>", Services.Shown);
        var document = Frame.AssertHarmless(body.Html);
        Assert.False(body.RemoteContent.IsBlocked);
        Assert.Equal(2, body.RemoteContent.References.Count);
        Assert.Equal(Services.ImageSource + "remote/token2", document.QuerySelector("img")!.GetAttribute("src"));
        Assert.Contains($"--cl-u-1:url(\"{Services.ImageSource}remote/token1\")", document.Head!.TextContent, StringComparison.Ordinal);
        Assert.Equal("on", document.DocumentElement.GetAttribute("data-cl-images"));
    }

    [Fact]
    public void Content_the_host_refuses_stays_blocked()
    {
        var body = Services.RenderHtml("<img src=http://a.example/1><img src=http://b.example/2>",
            Services.Blocked with { RemoteImageUrl = reference => reference.Index == 1 ? Services.ImageSource + "x" : null });
        Assert.True(body.RemoteContent.IsBlocked);
        Assert.Equal([Services.ImageSource + "x", null], Frame.AssertHarmless(body.Html).QuerySelectorAll("img").Select(image => image.GetAttribute("src")));
    }

    [Theory]
    [InlineData("<img src=http://t.example/ width=1 height=1>")]
    [InlineData("<img src=http://t.example/ height=0>")]
    [InlineData("<img src=http://t.example/ width=600 height='2px'>")]
    [InlineData("<img src=http://t.example/ style='width:1px;height:1px'>")]
    [InlineData("<img src=http://t.example/ style='display:none'>")]
    [InlineData("<img src=http://t.example/ style='opacity:0'>")]
    [InlineData("<img src=http://t.example/ style='max-height:0'>")]
    [InlineData("<img src=http://t.example/ hidden>")]
    [InlineData("<div style='visibility:hidden'><img src=http://t.example/></div>")]
    [InlineData("<div style='max-height:0px;overflow:hidden'><img src=http://t.example/></div>")]
    public void An_invisible_image_is_never_loaded(string markup)
    {
        var body = Services.RenderHtml(markup, Services.Shown);
        Assert.Equal((1, 0), (body.RemoteContent.TrackersRemoved, body.RemoteContent.References.Count));
        var image = Frame.AssertHarmless(body.Html).QuerySelector("img")!;
        Assert.False(image.HasAttribute("src") || image.HasAttribute("data-cl-r"));
    }

    [Fact]
    public void A_visible_image_is_no_tracker() =>
        Assert.Equal(0, Services.RenderHtml("<div style='max-height:100%'><img src=http://t.example/ width=100% height=20 style='opacity:0.5'></div>").RemoteContent.TrackersRemoved);

    [Fact]
    public void A_picture_that_depends_on_the_reader_is_never_requested()
    {
        var body = Services.RenderHtml("""
            <style>a:hover{background:url(http://t.example/h)} @media (min-width:1px){p{background:url(http://t.example/m)}} a:visited{background-image:url(http://t.example/v)}</style><p>x
            """, Services.Shown);
        Assert.Empty(body.RemoteContent.References);
        Assert.DoesNotContain("url(", SenderStyle(Frame.AssertHarmless(body.Html)), StringComparison.Ordinal);
    }

    [Fact]
    public void An_inline_image_gets_its_address_from_the_host()
    {
        var logo = new InlineImage("1.2", "logo@x.example", "image/png");
        var body = Services.RenderHtml("<img src='cid:LOGO%40x.example'><p style='background:url(cid:logo@x.example)'><img src='cid:other'>", images: logo);
        var document = Frame.AssertHarmless(body.Html);
        Assert.Equal([Services.ImageSource + "parts/42/1.2", null], document.QuerySelectorAll("img").Select(image => image.GetAttribute("src")));
        Assert.Contains($"url(\"{Services.ImageSource}parts/42/1.2\")", document.QuerySelector("p")!.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal(["1.2"], body.InlinePartIds);
        Assert.False(body.RemoteContent.IsBlocked);
    }

    [Fact]
    public void A_data_image_is_kept_if_it_is_what_it_claims()
    {
        var png = Convert.ToBase64String(Services.Png);
        var images = Read($"<img src='data:image/png;base64,{png}'><img src='data:image/jpeg;base64,{png}'><img src='data:image/svg+xml;base64,{png}'>")
            .QuerySelectorAll("img").Select(image => image.GetAttribute("src"));
        Assert.Equal([$"data:image/png;base64,{png}", null, null], images);
    }

    [Theory]
    [InlineData("https://bank.example/", "https://evil.example/", LinkWarningReason.TextHostMismatch, "evil.example")]
    [InlineData("www.bank.example", "https://evil.example/", LinkWarningReason.TextHostMismatch, "evil.example")]
    [InlineData("https://ba&shy;nk.exam&#8203;ple/", "https://evil.example/", LinkWarningReason.TextHostMismatch, "evil.example")]
    [InlineData("Go to https://bank.example/login&gt;", "https://evil.example/", LinkWarningReason.TextHostMismatch, "evil.example")]
    [InlineData("Sign in at www.bank.example.", "https://evil.example/", LinkWarningReason.TextHostMismatch, "evil.example")]
    [InlineData("Sign in", "http://192.0.2.1/", LinkWarningReason.IpHost, "192.0.2.1")]
    [InlineData("Sign in", "http://3221225985/", LinkWarningReason.IpHost, "192.0.2.1")]
    [InlineData("Sign in", "https://bank.example@evil.example/", LinkWarningReason.UserInfo, "evil.example")]
    [InlineData("Sign in", "https://b\u0430nk.example/", LinkWarningReason.ConfusableHost, "xn--bnk-6cd.example")]
    [InlineData("Sign in", "https://\u0440\u0430\u0443\u0440\u0430.example/", LinkWarningReason.ConfusableHost, null)]
    public void A_deceptive_link_is_reported(string text, string address, LinkWarningReason reason, string? host)
    {
        var body = Services.RenderHtml($"<p><a href='https://ok.example/'>fine</a><a href='{address}'>{text}</a>");
        var warning = Assert.Single(body.LinkWarnings);
        Assert.Equal((1, reason), (warning.Index, warning.Reason));
        Assert.Equal(host ?? warning.Host, warning.Host);
        Assert.All(warning.Host, c => Assert.True(char.IsAscii(c)));
        Assert.Equal(["1"], Frame.AssertHarmless(body.Html).QuerySelectorAll("[data-cl-w]").Select(link => link.GetAttribute("data-cl-w")));
    }

    [Theory]
    [InlineData("https://example.org/news", "https://www.example.org/news?id=1")]
    [InlineData("example.org", "https://click.example.org/x")]
    [InlineData("Read more...", "https://other.example/")]
    [InlineData("Version 1.2.3", "https://other.example/")]
    [InlineData("info@example.org", "https://other.example/")]
    [InlineData("m\u00FCller.example", "https://m\u00FCller.example/")]
    [InlineData("\u65E5\u672C", "https://\u65E5\u672C\u8A9E.example/")]
    public void An_honest_link_is_not_reported(string text, string address) =>
        Assert.Empty(Services.RenderHtml($"<a href='{address}'>{text}</a>").LinkWarnings);

    [Fact]
    public void Several_messages_can_be_rendered_at_once()
    {
        var expected = HostileMarkup.Styles.Select(markup => Services.RenderHtml(markup).Html).ToArray();
        Parallel.For(0, 400, run => Assert.Equal(expected[run % expected.Length], Services.RenderHtml(HostileMarkup.Styles[run % expected.Length]).Html));
    }

    [Fact]
    public void A_mistake_of_the_host_is_not_taken_for_a_hostile_mail()
    {
        Assert.Throws<ArgumentException>(() => Services.RenderHtml("x", Services.Blocked with { ImageSource = "https://x.example/; script-src *" }));
        Assert.Throws<ArgumentException>(() => Services.RenderHtml("x", Services.Blocked with { ImageSource = "/images/" }));
        Assert.ThrowsAny<InvalidOperationException>(() => Services.RenderHtml("<img src=http://x.example/>",
            Services.Blocked with { RemoteImageUrl = _ => "javascript:alert(1)" }));
        Assert.ThrowsAny<InvalidOperationException>(() => Services.RenderHtml("<img src=http://x.example/>",
            Services.Blocked with { RemoteImageUrl = _ => throw new FormatException() }));
    }

    private static AngleSharp.Html.Dom.IHtmlDocument Read(string html)
    {
        var body = Services.RenderHtml(html);
        Assert.Equal(RenderState.Ok, body.State);
        return Frame.AssertHarmless(body.Html);
    }

    private static string SenderStyle(IDocument document) =>
        string.Concat(document.QuerySelectorAll("style:not([data-cl])").Select(style => style.TextContent));
}
