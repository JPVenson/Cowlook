namespace Cowlook.Contracts;

/// <param name="Cultures">The languages of the user interface. The first is used when the browser asks for none of them.</param>
public sealed record UiInfo(
    string ProductName = "cowlook",
    string? BrandColor = null,
    string? LogoUrl = null,
    string? HelpUrl = null,
    string? SupportUrl = null,
    IReadOnlyList<string>? Cultures = null);
