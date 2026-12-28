namespace Cowlook.Rendering.Css;

internal sealed record CssMediaRule(IReadOnlyList<CssToken> Query, IReadOnlyList<CssRule> Rules) : CssRule;
