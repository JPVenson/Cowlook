namespace Cowlook.Rendering.Css;

internal sealed record CssStyleRule(IReadOnlyList<CssToken> Selector, IReadOnlyList<CssDeclaration> Declarations) : CssRule;
