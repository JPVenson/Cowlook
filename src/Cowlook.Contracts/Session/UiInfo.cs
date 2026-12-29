namespace Cowlook.Contracts;

/// <param name="Cultures">The languages of the user interface. The first is used when the browser asks for none of them.</param>
/// <param name="MeetingUrl">Where people meet online, if the operator offers that. <c>{id}</c> in it stands for a name nobody can guess.</param>
public sealed record UiInfo(
    string ProductName = "cowlook",
    string? BrandColor = null,
    string? LogoUrl = null,
    string? HelpUrl = null,
    string? SupportUrl = null,
    IReadOnlyList<string>? Cultures = null,
    string? MeetingUrl = null);
