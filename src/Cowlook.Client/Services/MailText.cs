using System.Globalization;
using System.Resources;
using Cowlook.Contracts;

namespace Cowlook.Client.Services;

internal sealed class MailText(string language)
{
    // Both catalogues travel with the client so switching languages doesn't require a reload.
    private static readonly ResourceManager English = new("Cowlook.Client.Resources.MailResources", typeof(MailText).Assembly);
    private static readonly ResourceManager German = new("Cowlook.Client.Resources.MailResourcesDe", typeof(MailText).Assembly);
    private static readonly ResourceManager SettingsEnglish = new("Cowlook.Client.Resources.SettingsResources", typeof(MailText).Assembly);
    private static readonly ResourceManager SettingsGerman = new("Cowlook.Client.Resources.SettingsResourcesDe", typeof(MailText).Assembly);

    public bool IsGerman { get; } = language == "de" ||
        (language == "auto" && CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de");

    public string Language => IsGerman ? "de" : "en";
    public CultureInfo Culture => CultureInfo.GetCultureInfo(IsGerman ? "de-DE" : "en-GB");

    public string this[string key] =>
        (IsGerman ? German : English).GetString(key, CultureInfo.InvariantCulture)
        ?? (IsGerman ? SettingsGerman : SettingsEnglish).GetString(key, CultureInfo.InvariantCulture)
        ?? throw new MissingManifestResourceException(key);

    public string FolderName(FolderSummary folder) => folder.Role switch
    {
        "inbox" => this["Inbox"],
        "sent" => this["Sent"],
        "drafts" => this["Drafts"],
        "archive" => this["Archive"],
        "trash" => this["Trash"],
        "junk" => this["Junk"],
        _ => folder.Name
    };

    public string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Concat(parts.Take(2).Select(part => StringInfo.GetNextTextElement(part))).ToUpper(Culture);
    }
}
