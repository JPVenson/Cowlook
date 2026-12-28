using Cowlook.Core.Rendering;
using Xunit;

namespace Cowlook.Rendering.Tests;

public sealed class MarkupFuzzTests
{
    private const int Runs = 1_000;

    private static readonly string[] Fragments =
    [
        "<", ">", "\"", "'", "`", "=", "/", "&", "&#", ";", "<!--", "-->", "--!>", "<![CDATA[", "]]>", "<?", "</", "/>", "\u0000", "\r", "\n", "\t",
        "{", "}", "(", ")", "[", "]", ":", "@", "\\", "/*", "*/", "!important", "url(", "var(--x,", "\\3c ", "@media screen{", "@import ", "&quot;",
        "&lt;", "&gt;", "<p>", "<a href=", "<b>", "<i>", "<table>", "<td>", "<style>", "</style>", "<svg>", "</svg>", "<math>", "<mtext>", "<title>",
        "<form>", "<select>", "<option>", "<button>", "<pre>\n", "<br>", "</p>", "</br>", "<body ", "<html ", "<head>", "<template>", "<noscript>",
        "<textarea>", "<xmp>", "<img src=x onerror=alert(1)>", " onload=alert(1) ", "javascript:", "http://t.example/", "cid:logo", "data:image/png;base64,",
        " style=\"", " class=x ", "<caption>", "<col>", "<li>", "<marquee>", "<object>", "<nobr>", "<font color=red>", "color:red", "background:"
    ];

    public static TheoryData<int> Seeds => [11, 23, 37];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Changed_attacks_leave_a_harmless_document(int seed)
    {
        var mutator = new Mutator(seed, [.. HostileMarkup.All], Fragments);
        for (var run = 0; run < Runs; run++)
        {
            var markup = mutator.Next();
            try
            {
                var body = Services.RenderHtml(markup, run % 2 == 0 ? Services.Blocked : Services.Shown);
                Assert.True(body.State is RenderState.Ok or RenderState.Empty, body.State.ToString());
                if (body.State == RenderState.Ok)
                {
                    Frame.AssertHarmless(body.Html);
                }

                var outgoing = Services.CleanOutgoing(markup);
                Assert.Equal(RenderState.Ok, outgoing.State);
                Frame.AssertHarmlessFragment(outgoing.Html, isOutgoing: true);

                // A draft is cleaned at every save, so cleaning must not change what is clean.
                Assert.Equal(outgoing.Html, Services.CleanOutgoing(outgoing.Html).Html);
            }
            catch (Exception exception)
            {
                Assert.Fail($"Seed {seed}, run {run}: {exception.Message}\n{markup}");
            }
        }
    }
}
