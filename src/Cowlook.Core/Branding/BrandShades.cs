namespace Cowlook.Core.Branding;

/// <summary>What one theme makes of the colour of an organisation, as <c>#rrggbb</c>.</summary>
/// <param name="Fill">Buttons, switches and the mark of today. It stands out from the page.</param>
/// <param name="OnFill">Text on <paramref name="Fill"/> and on <paramref name="Hover"/>.</param>
/// <param name="Text">The colour as text, on every ground of the theme.</param>
/// <param name="Selected">The ground of a selected row.</param>
public sealed record BrandShades(string Fill, string Hover, string OnFill, string Text, string StrongText, string Selected);
