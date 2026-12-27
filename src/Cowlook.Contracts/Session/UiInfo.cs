namespace Cowlook.Contracts;

public sealed record UiInfo(
    string ProductName = "cowlook",
    string? BrandColor = null,
    string? LogoUrl = null,
    string? HelpUrl = null,
    string? SupportUrl = null,
    IReadOnlyList<string>? Cultures = null);
