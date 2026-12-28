namespace Cowlook.Rendering.Css;

/// <param name="Name">In lower case.</param>
/// <param name="Value">Without white space at its ends and without the priority.</param>
internal sealed record CssDeclaration(string Name, IReadOnlyList<CssToken> Value, bool IsImportant);
