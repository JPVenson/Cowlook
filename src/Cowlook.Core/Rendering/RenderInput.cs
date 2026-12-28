namespace Cowlook.Core.Rendering;

/// <summary>A body whose parts the host fetched one by one.</summary>
public sealed record RenderInput(BodyPart Body)
{
    /// <summary>The text/plain alternative of an HTML body. It is shown when the HTML cannot be.</summary>
    public BodyPart? TextAlternative { get; init; }

    public IReadOnlyList<InlineImage> InlineImages { get; init; } = [];
}
