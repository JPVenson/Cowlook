namespace Cowlook.Core.Configuration;

/// <param name="DefaultCulture">Used when the browser asks for no language cowlook has.</param>
public sealed record UiOptions(string ProductName, Uri? HelpUrl, string DefaultCulture)
{
    /// <summary>The languages cowlook ships.</summary>
    public static readonly IReadOnlyList<string> ShippedCultures = ["en", "de"];
}
