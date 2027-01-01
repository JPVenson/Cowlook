namespace Cowlook.Contracts;

/// <param name="Cultures">The languages of the user interface. The first is used when the browser asks for none of them.</param>
/// <param name="BrandColor">The colour of the organisation. With it there is the accent <c>organisation</c>, and it is the default.</param>
/// <param name="LogoUrl">The logo of the organisation in place of cowlook's own.</param>
/// <param name="SupportUrl">Where the organisation helps its people: <c>https</c> or <c>mailto</c>.</param>
/// <param name="MeetingUrl">Where people meet online, if the operator offers that. <c>{id}</c> in it stands for a name nobody can guess.</param>
/// <param name="DarkLogoUrl">The logo for a dark ground, if there is one of its own.</param>
/// <param name="IsBrandLight">Whether black text stands on <paramref name="BrandColor"/>.</param>
public sealed record UiInfo(
    string ProductName = "cowlook",
    string? BrandColor = null,
    string? LogoUrl = null,
    string? HelpUrl = null,
    string? SupportUrl = null,
    IReadOnlyList<string>? Cultures = null,
    string? MeetingUrl = null,
    string? DarkLogoUrl = null,
    bool IsBrandLight = false)
{
    /// <summary>The accent that exists only with a colour of the organisation.</summary>
    public const string OrganisationAccent = "organisation";

    /// <summary>The logo for the header, which is dark with every accent but a light colour of the organisation.</summary>
    public string? FindHeaderLogo(string accent) => accent == OrganisationAccent && IsBrandLight ? LogoUrl : DarkLogoUrl ?? LogoUrl;
}
