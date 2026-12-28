using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

/// <summary>D-113: which messages may be shown on the dark canvas.</summary>
public sealed class ColourTests
{
    [Theory]
    [InlineData("<p>Plain</p>")]
    [InlineData("<p style='color:black'>x</p><p style='color:#000'>x</p><p style='color:rgb(0,0,0)'>x</p>")]
    [InlineData("<p style='color:windowtext;background:white'>x</p><p style='background-color:#FFFFFF;color:inherit'>x</p>")]
    [InlineData("<body bgcolor=white text='#000000' link='#0563C1' vlink='#954F72'><font color=black>x</font>")]
    [InlineData("<body bgcolor=FFFFFF><p style='background:transparent;border:none'>x")]
    [InlineData("<style>a:link, span.MsoHyperlink{color:#0563C1;text-decoration:underline} td > a.x:not(.y) , p a{color:red}</style><p>x")]
    [InlineData("<blockquote style='margin:0 0 0 .8ex;border-left:1px #ccc solid;padding-left:1ex'>quote</blockquote>")]
    [InlineData("<div style='border:none;border-top:solid #E1E1E1 1.0pt;padding:3.0pt 0cm 0cm 0cm'>From: x</div>")]
    [InlineData("<table border=1 style='border-collapse:collapse;border:solid windowtext 1.0pt'><td style='border:1px solid black'>x</table>")]
    [InlineData("<p style='text-decoration:underline;font-weight:bold;box-shadow:none'>x</p>")]
    public void Defaults_of_mail_programs_are_no_colours(string html) => Assert.False(Render(html).HasOwnColours);

    [Theory]
    [InlineData("<p style='color:#1F497D'>x</p>")]
    [InlineData("<p style='background:#f4f4f4'>x</p>")]
    [InlineData("<p style='background-image:linear-gradient(red,blue)'>x</p>")]
    [InlineData("<p style='border-left:2px solid blue'>x</p>")]
    [InlineData("<p style='outline-color:hsl(10 20% 30%)'>x</p>")]
    [InlineData("<style>.x{color:navy}</style><p>x")]
    [InlineData("<style>@media screen{.x{background:tan}}</style><p>x")]
    [InlineData("<style>a, p{color:red}</style><p>x")]
    [InlineData("<style>.a{color:red}</style><p>x")]
    [InlineData("<style>a p{color:red}</style><p>x")]
    [InlineData("<style>p[class=a]{color:red}</style><p>x")]
    [InlineData("<style>p:not(a){color:red}</style><p>x")]
    [InlineData("<font color=red>x</font>")]
    [InlineData("<table bgcolor='#336699'><td>x</table>")]
    [InlineData("<table background='http://x.example/bg.png'><td>x</table>")]
    [InlineData("<body text=blue>x")]
    public void A_colour_the_sender_chose_makes_a_light_card(string html) => Assert.True(Render(html).HasOwnColours);

    [Fact]
    public void Defaults_are_taken_out_so_that_the_text_follows_the_theme()
    {
        var document = Frame.AssertHarmless(Render("""
            <body bgcolor=white text=black link=blue><p style="color:black;background-color:white;margin:0">x</p>
            <table style="border:1px solid black"><td><font color="#000000">y</font></table><a href="http://x.example" style="color:windowtext">z</a>
            """).Html);
        Assert.Empty(document.Body!.Attributes);
        Assert.Equal("color: canvastext; margin: 0;", document.QuerySelector("p")!.GetAttribute("style"));
        Assert.Equal("border: 1px solid;", document.QuerySelector("table")!.GetAttribute("style"));
        Assert.False(document.QuerySelector("font")!.HasAttribute("color"));

        // Without a colour of its own the text of this link would turn blue, which its author did not want.
        Assert.Equal("color: canvastext;", document.QuerySelector("a")!.GetAttribute("style"));
    }

    [Fact]
    public void One_colour_keeps_all_others()
    {
        var document = Frame.AssertHarmless(Render("<body bgcolor=white text=black><p style='color:black'>x</p><p style='color:red'>y</p>").Html);
        Assert.Equal(("white", "black"), (document.Body!.GetAttribute("bgcolor"), document.Body.GetAttribute("text")));
        Assert.Equal("color: rgba(0, 0, 0, 1);", document.QuerySelector("p")!.GetAttribute("style"));
    }

    [Fact]
    public void A_sender_cannot_choose_the_theme()
    {
        var html = Frame.AssertHarmless(Render("""
            <style>:root{color-scheme:dark} @media (prefers-color-scheme:dark){p{color:#fff;background:#000}}</style><p style="color-scheme:dark">x
            """).Html);
        Assert.Empty(html.QuerySelectorAll("style:not([data-cl]), p[style]"));
    }

    private static RenderedBody Render(string html)
    {
        var body = Services.RenderHtml(html);
        Assert.Equal(RenderState.Ok, body.State);
        return body;
    }
}
