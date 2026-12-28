namespace Cowlook.Core.Rendering;

/// <param name="State">With anything but <see cref="RenderState.Ok"/> the fragment is empty and must not be saved.</param>
/// <param name="Html">A fragment without document wrapper.</param>
/// <param name="WasReduced">Something beyond normalisation was removed, so the user should be told.</param>
/// <param name="ContentIds">The inline images the fragment refers to.</param>
public sealed record OutgoingHtml(RenderState State, string Html, bool WasReduced, IReadOnlyList<string> ContentIds);
