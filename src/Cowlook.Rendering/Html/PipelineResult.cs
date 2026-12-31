using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <param name="Html">A document for <see cref="RenderProfile.Read"/>, a fragment otherwise.</param>
/// <param name="WasReduced">An element, an address or a meaningful attribute was removed.</param>
/// <param name="Removed">Names of what was removed, as they stand in the source: "&lt;script&gt;", "onclick", "position".</param>
internal sealed record PipelineResult(
    string Html,
    bool HasOwnColours,
    RemoteContent RemoteContent,
    IReadOnlyList<LinkWarning> LinkWarnings,
    IReadOnlyList<InlineImage> InlineImages,
    IReadOnlyList<string> ContentIds,
    bool WasReduced,
    IReadOnlyList<string> Removed,
    RenderStats Stats);
