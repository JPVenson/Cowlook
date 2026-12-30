using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Everything one run of the pipeline is told about its surroundings.</summary>
internal sealed record PipelineRequest(RenderProfile Profile)
{
    /// <summary>The images of the message by content id. Null where the ids are not known yet: every well-formed one passes.</summary>
    public IReadOnlyDictionary<string, InlineImage>? Images { get; init; }

    public Func<InlineImage, string?>? InlineImageUrl { get; init; }

    public Func<RemoteReference, string?>? RemoteImageUrl { get; init; }

    public Func<string, string>? MailLink { get; init; }

    public Func<string, string, LinkWarningReason, string>? WarnedLink { get; init; }

    public bool WithoutLinks { get; init; }

    /// <summary>The prefix for the policy of the frame. Used by <see cref="RenderProfile.Read"/> alone.</summary>
    public string ImageSource { get; init; } = "";

    public OutgoingHtmlOptions Outgoing { get; init; } = OutgoingHtmlOptions.Default;

    /// <summary>Takes an image out of a data address and returns its content id.</summary>
    public Func<string, byte[], string>? EmbedImage { get; init; }

    /// <summary>The source was made from text by cowlook itself.</summary>
    public bool IsText { get; init; }

    public bool KeepsStyleElements => Profile is RenderProfile.Read or RenderProfile.OutgoingQuote;

    /// <summary>
    /// The result can get into the page of cowlook itself, where the editor lives. No frame keeps it in its place there.
    /// </summary>
    public bool EntersEditor => Profile is RenderProfile.EditorQuote or RenderProfile.OutgoingBody;

    public bool IsOutgoing => Profile is RenderProfile.OutgoingBody or RenderProfile.OutgoingQuote;
}
