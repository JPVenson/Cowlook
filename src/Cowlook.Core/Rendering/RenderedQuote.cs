namespace Cowlook.Core.Rendering;

/// <param name="State">Anything but <see cref="RenderState.Ok"/> means that the quote holds the text of the original only.</param>
/// <param name="Html">A fragment inside one element with the class cowlook-quote.</param>
/// <param name="Text">The quote for a plain-text message, each line behind "> ".</param>
/// <param name="InlineImages">
/// The images the fragment refers to. For <see cref="QuoteRendition.Attached"/> the reply has to carry them under the same content ids.
/// </param>
public sealed record RenderedQuote(
    RenderState State, string Html, string Text, bool IsTruncated, IReadOnlyList<InlineImage> InlineImages);
