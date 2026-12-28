namespace Cowlook.Core.Rendering;

public sealed record QuoteOptions
{
    public QuoteRendition Rendition { get; init; } = QuoteRendition.Attached;

    /// <summary>From, sent, to, cc and subject of the original. Empty leaves the header and its rule out.</summary>
    public IReadOnlyList<QuoteHeaderLine> Header { get; init; } = [];

    /// <summary>The address of an inline image for <see cref="QuoteRendition.Editor"/>. Null leaves the images out.</summary>
    public Func<InlineImage, string?>? InlineImageUrl { get; init; }
}
