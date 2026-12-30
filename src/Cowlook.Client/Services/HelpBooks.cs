using Cowlook.Client.Core.Services.Help;

namespace Cowlook.Client.Services;

/// <summary>The guides from <c>docs/guides</c>, which travel with the client as its texts do.</summary>
internal static class HelpBooks
{
    private static readonly Lazy<HelpBook> English = new(() => Read("en")), German = new(() => Read("de"));

    public static HelpBook In(string language) => (language == "de" ? German : English).Value;

    private static HelpBook Read(string language)
    {
        using var reader = new StreamReader(typeof(HelpBooks).Assembly.GetManifestResourceStream($"help.{language}.md")!);
        return HelpBook.Parse(reader.ReadToEnd());
    }
}
