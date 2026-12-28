using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <param name="Html">A document for <see cref="RenderProfile.Read"/>, a fragment otherwise.</param>
/// <param name="WasReduced">An element, an address or a meaningful attribute was removed.</param>
internal sealed record PipelineResult(
    string Html,
    bool HasOwnColours,
    RemoteContent RemoteContent,
    IReadOnlyList<LinkWarning> LinkWarnings,
    IReadOnlyList<InlineImage> InlineImages,
    IReadOnlyList<string> ContentIds,
    bool WasReduced,
    RenderStats Stats);
