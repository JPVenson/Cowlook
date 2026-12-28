namespace Cowlook.Core.Rendering;

/// <summary>The result of the pipeline for one body. It does not change with theme or remote content.</summary>
public sealed record RenderedBody
{
    public required RenderState State { get; init; }

    public required RenderSource Source { get; init; }

    /// <summary>
    /// A complete document for the srcdoc attribute of the sandboxed frame, to be assigned unchanged. For
    /// <see cref="RenderState.TooLarge"/>, <see cref="RenderState.TooComplex"/> and <see cref="RenderState.Unsafe"/> it shows
    /// the text of the message. Empty for <see cref="RenderState.Empty"/> and <see cref="RenderState.Failed"/>.
    /// </summary>
    public required string Html { get; init; }

    /// <summary>The message as plain text with line feeds. This is text, not markup.</summary>
    public required string Text { get; init; }

    /// <summary>D-113: true is a light card in the dark theme, false can be shown dark.</summary>
    public bool HasOwnColours { get; init; }

    /// <summary>What <see cref="Html"/> shows was cut at a limit. This happens to text only.</summary>
    public bool IsTruncated { get; init; }

    public RemoteContent RemoteContent { get; init; } = RemoteContent.None;

    public IReadOnlyList<LinkWarning> LinkWarnings { get; init; } = [];

    /// <summary>The parts the HTML shows. They need no entry in the attachment list.</summary>
    public IReadOnlyList<string> InlinePartIds { get; init; } = [];

    public int PipelineVersion { get; init; } = RenderingLimits.PipelineVersion;

    public RenderStats Stats { get; init; } = RenderStats.None;
}
