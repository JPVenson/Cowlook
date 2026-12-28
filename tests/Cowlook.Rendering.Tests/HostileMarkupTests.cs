using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class HostileMarkupTests
{
    public static TheoryData<string> Corpus => [.. HostileMarkup.All];

    [Theory]
    [MemberData(nameof(Corpus))]
    public void An_attack_leaves_a_harmless_document(string markup)
    {
        foreach (var options in (RenderOptions[])[Services.Blocked, Services.Shown])
        {
            var body = Services.RenderHtml(markup, options);

            // A refusal would be safe as well, but it would hide that the pipeline cannot handle the input.
            Assert.Equal(RenderState.Ok, body.State);
            Frame.AssertHarmless(body.Html);
        }
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void An_attack_around_other_content_leaves_the_content(string markup)
    {
        var body = Services.RenderHtml("<div><p>before</p>" + markup);
        Assert.Equal(RenderState.Ok, body.State);
        Assert.Equal("before", Frame.AssertHarmless(body.Html).QuerySelector("p")!.TextContent);
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    public void An_attack_never_reaches_the_editor_or_another_recipient(string markup)
    {
        var input = new RenderInput(Services.Html(markup));
        foreach (var rendition in Enum.GetValues<QuoteRendition>())
        {
            var quote = Services.Get<IQuoteRenderer>().RenderQuote(input, new() { Rendition = rendition });
            Assert.Equal(RenderState.Ok, quote.State);
            Frame.AssertHarmlessFragment(quote.Html, isOutgoing: true);
        }

        var outgoing = Services.CleanOutgoing(markup);
        Assert.Equal(RenderState.Ok, outgoing.State);
        Frame.AssertHarmlessFragment(outgoing.Html, isOutgoing: true);
    }

    [Fact]
    public void The_checks_notice_the_attacks_without_the_pipeline()
    {
        // Two of them are harmless in every current browser: text that stays inside an attribute, and a word in wide letters.
        var missed = HostileMarkup.All.Where(markup => Record.Exception(() => Frame.AssertHarmlessFragment(markup, isOutgoing: true)) is null);
        Assert.Equal(2, missed.Count());
    }
}
