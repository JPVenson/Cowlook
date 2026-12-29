namespace Cowlook.Core.Configuration;

/// <param name="MeetingUrl">Where people meet online. <c>{id}</c> in it becomes a name nobody can guess.</param>
/// <param name="DefaultCulture">Used when the browser asks for no language cowlook has.</param>
public sealed record UiOptions(string ProductName, Uri? HelpUrl, string DefaultCulture, Uri? MeetingUrl = null)
{
    /// <summary>The languages cowlook ships.</summary>
    public static readonly IReadOnlyList<string> ShippedCultures = ["en", "de"];
}
