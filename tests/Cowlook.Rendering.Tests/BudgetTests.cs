using System.Diagnostics;
using System.Text;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Rendering.Tests;

/// <summary>Input that is meant to exhaust the server. The clock stands still, so the result depends on the budgets alone.</summary>
public sealed class BudgetTests
{
    private static readonly IMessageRenderer Renderer = Services.Get<IMessageRenderer>();

    /// <summary>Far more than any of these takes, and far less than quadratic time would.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Fact]
    public void A_body_over_the_limit_is_shown_as_text_without_being_parsed()
    {
        var body = Render("<p>First words</p>" + new string('x', RenderingLimits.MaxHtmlBytes), RenderState.TooLarge);
        Assert.Equal(RenderSource.HtmlAsText, body.Source);
        Assert.True(body.IsTruncated);
        Assert.StartsWith("First words", Frame.AssertHarmless(body.Html).Body!.TextContent, StringComparison.Ordinal);
        Assert.StartsWith("First words", body.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_of_the_sender_is_preferred_to_derived_text()
    {
        var body = Renderer.RenderBody(new(Services.Html(Repeat("<div>", 1_000))) { TextAlternative = Services.Text("The same as text") }, Services.Blocked);
        Assert.Equal((RenderState.TooComplex, RenderSource.PlainText, "The same as text"), (body.State, body.Source, body.Text));
        Assert.Equal("The same as text", Frame.AssertHarmless(body.Html).Body!.TextContent);
    }

    [Theory]
    [InlineData("<div>", 400_000)]
    [InlineData("<b>", 500_000)]
    [InlineData("<b><p>", 200_000)]
    [InlineData("<table><tr><td>", 100_000)]
    [InlineData("<a href=http://x.example/><table><td>", 50_000)]
    [InlineData("<ul><li>", 200_000)]
    [InlineData("<blockquote>x", 100_000)]
    [InlineData("<br>", 400_000)]
    [InlineData("<!---->x", 250_000)]
    public void A_tree_beyond_the_budget_is_shown_as_text(string part, int count) => Render("<p>Words</p>" + Repeat(part, count), RenderState.TooComplex);

    [Fact]
    public void An_element_with_too_many_attributes_is_refused() =>
        Render("<p " + string.Concat(Enumerable.Range(0, 100_000).Select(index => $"a{index}=x ")) + ">x", RenderState.TooComplex);

    [Fact]
    public void Output_beyond_the_budget_is_refused() =>
        Render(Repeat($"<p style='background:linear-gradient({Repeat("red,", 15_000)}blue)'>x</p>", 20), RenderState.TooComplex);

    [Theory]
    [InlineData("<script></script>x", 49_000)]
    [InlineData("<x>y</x>", 49_000)]
    [InlineData("<svg/>x", 49_000)]
    [InlineData("<!---->x", 90_000)]
    [InlineData("<img src=http://x.example/a>", 49_000)]
    [InlineData("<a href=http://x.example/a>http://y.example</a> ", 40_000)]
    [InlineData("<p><button><p>x</button>", 12_000)]
    [InlineData("&", 400_000)]
    [InlineData("</p>", 40_000)]
    public void Wide_input_within_the_budget_is_rendered(string part, int count) => Render(Repeat(part, count), RenderState.Ok);

    [Theory]
    [InlineData("a{color:red}", 10_000)]
    [InlineData("a,", 60_000)]
    [InlineData("@media screen{", 9_000)]
    [InlineData("@media screen{a{color:red}}", 4_500)]
    [InlineData(":not(", 20_000)]
    [InlineData("a{width:calc(", 10_000)]
    [InlineData("a{", 60_000)]
    [InlineData("@x{", 40_000)]
    [InlineData("/*", 60_000)]
    [InlineData("\\", 120_000)]
    [InlineData("\"", 120_000)]
    [InlineData("a{b:url(", 16_000)]
    public void A_hostile_style_sheet_does_no_harm(string part, int count)
    {
        Render("<style>" + Repeat(part, count) + "</style><p>x", RenderState.Ok);
        Render("<p style=\"" + Repeat(part, count / 2).Replace("\"", "&quot;", StringComparison.Ordinal) + "\">x", RenderState.Ok);
    }

    [Fact]
    public void Style_sheets_beyond_the_budget_are_left_out()
    {
        var body = Render(Repeat("<style>p{margin:0}</style>", 40) + "<style>" + Repeat("p{margin:0}", 13_000) + "</style><p>x", RenderState.Ok);
        Assert.Equal(RenderPolicy.MaxStyleElements, Frame.AssertHarmless(body.Html).QuerySelectorAll("style:not([data-cl])").Length);
        body = Render("<style>" + Repeat("p{margin:0}", 7_000) + "</style><p>x", RenderState.Ok);
        Assert.Equal(RenderPolicy.MaxStyleRules, body.Html.Split("p{margin: 0;}").Length - 1);
        Assert.Equal(2, Render("<style>@media screen{@media screen{@media screen{p{margin:0}@media screen{p{margin:1px}}}}}</style><p>x", RenderState.Ok)
            .Html.Split("p{margin").Length);
    }

    [Fact]
    public void References_and_links_beyond_the_limit_are_dropped_and_counted()
    {
        var body = Render(string.Concat(Enumerable.Range(0, 300).Select(index => $"<img src=http://x.example/{index}>")), RenderState.Ok);
        Assert.Equal((RenderPolicy.MaxRemoteReferences, 100), (body.RemoteContent.References.Count, body.RemoteContent.Dropped));
        body = Render(Repeat("<a href=http://x.example/>x</a>", RenderPolicy.MaxLinks + 10), RenderState.Ok);
        Assert.Equal(RenderPolicy.MaxLinks, Frame.AssertHarmless(body.Html).QuerySelectorAll("a[href]").Length);
    }

    [Fact]
    public void A_very_long_value_is_dropped_and_the_element_stays()
    {
        var body = Render($"<p title='{new string('x', RenderPolicy.MaxAttributeLength + 1)}' align=left>x</p>", RenderState.Ok);
        var paragraph = Frame.AssertHarmless(body.Html).QuerySelector("p")!;
        Assert.Equal((null, "left"), (paragraph.GetAttribute("title"), paragraph.GetAttribute("align")));
        Assert.False(Frame.AssertHarmless(Render($"<a href='http://x.example/{new string('x', 9_000)}'>x</a>", RenderState.Ok).Html).QuerySelector("a")!.HasAttribute("href"));
    }

    [Fact]
    public void Work_that_takes_too_long_ends_between_two_steps()
    {
        var body = CreateRenderer(new HurriedClock()).RenderBody(new(Services.Html("<p>Words</p>")), Services.Blocked);
        Assert.Equal((RenderState.TooComplex, "Words"), (body.State, body.Text));
        Assert.Equal("Words", Frame.AssertHarmless(body.Html).Body!.TextContent);
    }

    [Theory]
    [InlineData("&")]
    [InlineData("<")]
    [InlineData("\n")]
    [InlineData(">\nx\n")]
    [InlineData(">>>>>>>>>>>>>>>>>>>>>>>>\nx\n")]
    [InlineData("http://a ")]
    [InlineData("http://")]
    [InlineData("(((((http://a)")]
    [InlineData("x \n")]
    public void Text_of_any_kind_fits(string part)
    {
        var text = Repeat(part, (RenderingLimits.MaxTextBytes / part.Length) + 10);
        foreach (var isFlowed in (bool[])[false, true])
        {
            var watch = Stopwatch.StartNew();
            var body = Renderer.RenderBody(new(Services.Text(text, isFlowed)), Services.Blocked);
            Assert.True(watch.Elapsed < Patience, watch.Elapsed.ToString());
            Assert.Contains(body.State, (RenderState[])[RenderState.Ok, RenderState.Empty]);
            Assert.True(body.IsTruncated);
            Assert.True(body.State == RenderState.Empty || body.Html.Length > 0);
        }
    }

    private static RenderedBody Render(string html, RenderState expected)
    {
        var watch = Stopwatch.StartNew();
        var body = Renderer.RenderBody(new(new BodyPart(Encoding.UTF8.GetBytes(html), BodyKind.Html, "utf-8")), Services.Blocked);
        Assert.True(watch.Elapsed < Patience, watch.Elapsed.ToString());
        Assert.Equal(expected, body.State);
        Assert.NotEmpty(body.Html);
        return body;
    }

    private static string Repeat(string part, int count) => new StringBuilder(part.Length * count).Insert(0, part, count).ToString();

    private static IMessageRenderer CreateRenderer(TimeProvider clock) =>
        new ServiceCollection().AddSingleton(clock).AddCowlookRendering().BuildServiceProvider().GetRequiredService<IMessageRenderer>();

    /// <summary>Every look at this clock finds one more second gone.</summary>
    private sealed class HurriedClock : TimeProvider
    {
        private long _now;

        public override long GetTimestamp() => _now += TimestampFrequency;
    }
}
