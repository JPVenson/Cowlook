using System.Text;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Cowlook.Rendering.Text;

namespace Cowlook.Rendering;

internal sealed class QuoteRenderer(BodyRenderer renderer) : IQuoteRenderer
{
    private const string QuoteStart = "<div class=\"cowlook-quote\">";

    public RenderedQuote RenderQuote(Stream message, QuoteOptions options)
    {
        var source = MessageSource.Read(message);
        return source.IsUnreadable ? Write(RenderState.Failed, null, "", isTruncated: false, options)
            : Render(source.ReadPieces(), source.ReadImages(), options);
    }

    public RenderedQuote RenderQuote(RenderInput input, QuoteOptions options) =>
        Render([new(input.Body, input.TextAlternative)], MessageSource.ById(input.InlineImages), options);

    private RenderedQuote Render(IReadOnlyList<BodyRenderer.Piece> pieces, IReadOnlyDictionary<string, InlineImage> images, QuoteOptions options)
    {
        var isAttached = options.Rendition == QuoteRendition.Attached;
        var outcome = renderer.Render(pieces, new(isAttached ? RenderProfile.OutgoingQuote : RenderProfile.EditorQuote)
        {
            Images = images,
            InlineImageUrl = options.InlineImageUrl
        }, isTextOnly: false);
        return Write(outcome.State, outcome.Result, outcome.Text, outcome.IsTruncated, options);
    }

    private static RenderedQuote Write(RenderState state, PipelineResult? result, string text, bool isTruncated, QuoteOptions options)
    {
        var html = new StringBuilder(QuoteStart);
        var plain = new StringBuilder();
        if (options.Header.Count > 0)
        {
            html.Append("<hr><p>");
            foreach (var line in options.Header)
            {
                html.Append("<b>").Append(Encode(line.Label)).Append(":</b> ").Append(Encode(line.Value)).Append("<br>");
                Quote(plain, $"{OneLine(line.Label)}: {OneLine(line.Value)}");
            }

            html.Append("</p>");
            Quote(plain, "");
        }

        html.Append(result?.Html).Append("</div>");
        foreach (var line in text.Split('\n'))
        {
            Quote(plain, line);
        }

        return new(state, html.ToString(), plain.ToString(), isTruncated, result?.InlineImages ?? []);
    }

    private static string Encode(string value) => HtmlText.Encode(OneLine(value));

    private static string OneLine(string value) => string.Concat(value.Select(c => char.IsControl(c) ? ' ' : c));

    /// <summary>A line that is quoted already gets its mark without a space, as other mail programs write it.</summary>
    private static void Quote(StringBuilder target, string line) =>
        target.Append(line.StartsWith('>') ? ">" : "> ").Append(line).Append('\n');
}
