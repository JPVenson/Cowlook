using Cowlook.Core.Rendering;
using Cowlook.Rendering.Html;
using Cowlook.Rendering.Text;

namespace Cowlook.Rendering;

/// <summary>
/// Leads a body through the pipeline and falls back to its text when the pipeline refuses it (10-security, 3.8). Text takes the
/// same way as HTML; there is no second one into the frame.
/// </summary>
internal sealed class BodyRenderer(HtmlPipeline pipeline)
{
    /// <summary>One part of a body, decoded.</summary>
    /// <param name="Text">The text a sender supplied beside HTML. Null if there is none.</param>
    /// <param name="HasSharedText">The text of an earlier piece already covers this one.</param>
    internal sealed record Piece(BodyPart Body, BodyPart? Text, bool HasSharedText = false);

    /// <summary>What came out, still independent of the consumer.</summary>
    internal sealed record Outcome(
        RenderState State, RenderSource Source, PipelineResult? Result, string Text, bool IsTruncated);

    public Outcome Render(IReadOnlyList<Piece> pieces, PipelineRequest request, bool isTextOnly)
    {
        var text = ReadText(pieces, out var source, out var isTruncated);
        var hasHtml = pieces.Any(piece => piece.Body.Kind == BodyKind.Html);
        if (pieces.All(piece => IsBlank(piece.Body)))
        {
            return new(RenderState.Empty, source, null, "", isTruncated);
        }

        if (!hasHtml || isTextOnly)
        {
            return RenderText(pieces, text, source, request, RenderState.Ok, isTruncated);
        }

        if (pieces.Any(piece => piece.Body.Kind == BodyKind.Html && piece.Body.Content.Length > RenderingLimits.MaxHtmlBytes))
        {
            return RenderText(pieces, text, source, request, RenderState.TooLarge, isTruncated);
        }

        try
        {
            var result = pipeline.Run([.. pieces.Select(piece => ToHtml(piece.Body))], request);
            return new(RenderState.Ok, RenderSource.Html, result, text, IsTruncated: false);
        }
        catch (RenderAbortException exception)
        {
            return RenderText(pieces, text, source, request, exception.State, isTruncated);
        }
    }

    private Outcome RenderText(IReadOnlyList<Piece> pieces, string text, RenderSource source, PipelineRequest request,
        RenderState state, bool isTruncated)
    {
        // Text of a sender may be flowed, so it is read again from its part. Derived text has fixed lines.
        var html = source == RenderSource.PlainText
            ? string.Concat(pieces.Where(piece => !piece.HasSharedText).Select(piece => ToHtml(piece.Text ?? piece.Body)))
            : PlainTextToHtml.Convert(text);
        try
        {
            return new(state, source, pipeline.Run([html], request with { IsText = true }), text, isTruncated);
        }
        catch (RenderAbortException exception)
        {
            // Text within its limit fits the budgets, so this means a defect or a machine without time. The text is still there.
            return new(state == RenderState.Ok ? exception.State : state, source, null, text, isTruncated);
        }
    }

    /// <summary>The plain-text variant: what the sender supplied, or what the HTML says.</summary>
    private static string ReadText(IReadOnlyList<Piece> pieces, out RenderSource source, out bool isTruncated)
    {
        var isDerived = pieces.Any(piece => piece.Body.Kind == BodyKind.Html && piece.Text is null && !piece.HasSharedText);
        source = isDerived ? RenderSource.HtmlAsText : RenderSource.PlainText;
        var text = string.Join("\n\n", pieces.Where(piece => !piece.HasSharedText).Select(ReadText).Where(part => part.Length > 0));
        isTruncated = text.Length > RenderingLimits.MaxTextBytes || pieces.Any(piece => IsCut(piece.Text) || IsCut(piece.Body));
        return text.Length > RenderingLimits.MaxTextBytes ? text[..RenderingLimits.MaxTextBytes] : text;
    }

    private static string ReadText(Piece piece) =>
        (piece.Text ?? piece.Body) is var part && part.Kind == BodyKind.Html
            ? HtmlToPlainText.Convert(Decode(part))
            : TextLines.Unfold(Decode(part), part.Kind == BodyKind.FlowedText, part.DelSp);

    private static bool IsCut(BodyPart? part) => part is not null && part.Content.Length > LimitOf(part);

    private static int LimitOf(BodyPart part) => part.Kind == BodyKind.Html ? RenderingLimits.MaxHtmlBytes : RenderingLimits.MaxTextBytes;

    private static string Decode(BodyPart part) => TextDecoder.Decode(
        part.Content.Span[..Math.Min(part.Content.Length, LimitOf(part))], part.Charset, part.Kind == BodyKind.Html);

    private static string ToHtml(BodyPart part) => part.Kind == BodyKind.Html
        ? Decode(part)
        : PlainTextToHtml.Convert(Decode(part), part.Kind == BodyKind.FlowedText, part.DelSp);

    private static bool IsBlank(BodyPart part) => part.Content.Span.Trim(" \t\r\n"u8).IsEmpty;
}
