using Cowlook.Core.Branding;

namespace Cowlook.Core.Configuration;

/// <param name="MeetingUrl">Where people meet online. <c>{id}</c> in it becomes a name nobody can guess.</param>
/// <param name="DefaultCulture">Used when the browser asks for no language cowlook has.</param>
public sealed record UiOptions(string ProductName, Uri? HelpUrl, string DefaultCulture, Uri? MeetingUrl = null)
{
    /// <summary>The languages cowlook ships.</summary>
    public static readonly IReadOnlyList<string> ShippedCultures = ["en", "de"];

    /// <summary>Where people of the organisation find help: a page or a mail address.</summary>
    public Uri? SupportUrl { get; init; }

    /// <summary>The colour of the organisation, if the operator gave one.</summary>
    public BrandPalette? Brand { get; init; }

    /// <summary>Holds the logo of the organisation.</summary>
    public string? BrandingDirectory { get; init; }
}
