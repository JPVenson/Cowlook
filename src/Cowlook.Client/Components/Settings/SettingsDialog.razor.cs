using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Settings;

public sealed partial class SettingsDialog
{
    private const string QuarantinePage = "quarantine";
    private const string TemporaryPage = "temporaryAddresses";
    private const string ProtectionPage = "protection";
    private const string FetchPage = "mailFetch";
    private static readonly SettingsCategory Account = new("account", "SettingsAccounts", Icon: "person");
    private static readonly SettingsCategory General = new("general", "SettingsGeneral", Icon: "settings");
    private static readonly SettingsCategory MailCategory = new("mail", "Mail", Icon: "mail");
    private static readonly SettingsCategory CalendarCategory = new("calendar", "Calendar", Icon: "calendar");
    private static readonly SettingsCategory[] Categories = [Account, General, MailCategory, CalendarCategory];

    private static readonly SettingsPage[] Catalog =
    [
        new("list", "Mail", MailCategory, ["list", "density", "sender", "preview"]),
        new("rules", "Rules", MailCategory, ["rules", "filter", "sort", "move", "sieve", "Filter"]),
        new(ProtectionPage, "Protection", MailCategory, ["spam", "junk", "whitelist", "blacklist", "safe senders", "sichere absender", "allow", "block", "erlauben", "sperren", "tls", "encryption", "verschluesselung", "quarantine", "quarantaene", "score"]),
        new("cleanUps", "CleanUps", MailCategory, ["sweep", "clean", "retention", "aufraeumen", "alt", "old", "trash", "papierkorb", "delete", "loeschen"]),
        new("newsletters", "Newsletters", MailCategory, ["subscription", "abonnement", "abo", "unsubscribe", "abmelden", "abbestellen", "newsletter", "bulk"]),
        new("forwarding", "Forwarding", MailCategory, ["forward", "redirect", "Umleitung"]),
        new("reading", "SettingsReading", MailCategory, ["reading", "pane", "position"]),
        new("categories", "SettingsCategoriesPage", MailCategory, ["category", "label", "kategorie", "etikett", "colour", "farbe"]),
        new("highlights", "Highlights", MailCategory, ["conditional formatting", "bedingte formatierung", "colour", "color", "farbe", "highlight", "hervorheben"]),
        new("quickSteps", "QuickSteps", MailCategory, ["quick step", "quicksteps", "schritt", "macro", "makro", "action", "aktion"]),
        new("actions", "Actions", MailCategory, ["customize", "customise", "anpassen", "toolbar", "symbolleiste", "befehl", "command", "button", "hover", "action", "aktion"]),
        new("compose", "SettingsCompose", MailCategory, ["compose", "signature", "signatur", "sender", "absender", "undo", "bcc", "reply"]),
        new("templates", "Templates", MailCategory, ["template", "vorlage", "snippet", "baustein", "my templates", "text"]),
        new("keys", "Keys.Title", MailCategory, ["s/mime", "smime", "pgp", "gpg", "openpgp", "key", "certificate", "sign", "encrypt", "schluessel", "zertifikat", "signieren", "verschluesseln"]),
        new("calendar", "Calendar", CalendarCategory, ["calendar", "kalender", "week", "woche", "reminder", "erinnerung", "work", "arbeit"]),
        new("appearance", "SettingsAppearance", General, ["theme", "light", "dark"]),
        new("notifications", "SettingsNotifications", General, ["notification", "benachrichtigung", "desktop"]),
        new("language", "SettingsLanguageTime", General, ["language", "sprache", "culture", "date", "datum", "time", "zeit", "zone"]),
        new("keyboard", "KeyboardShortcuts", General, ["keyboard", "tastatur", "shortcut", "keys", "tasten"]),
        new("account", "SettingsAccount", Account, ["account", "profile", "password", "passwort", "app password", "spam", "quarantine", "quarantaene", "two-factor", "devices", "geraete", "sessions", "sitzungen", "abmelden", "sogo", "mailcow"]),
        new(FetchPage, "MailFetch", Account, ["import", "importieren", "sync job", "imapsync", "synchronise", "migrate", "umzug", "fetch", "abholen", "gmail", "gmx", "old provider"]),
        new("storage", "SettingsStorage", Account, ["storage", "quota", "size", "full", "speicher", "groesse", "voll"]),
        new(TemporaryPage, "TemporaryAddresses", Account, ["alias", "temporary", "temporaer", "wegwerf", "disposable", "spam", "address", "adresse"]),
        new(QuarantinePage, "Link.quarantine", Account, ["quarantine", "quarantaene", "spam", "virus", "junk", "held back"]),
        new("replies", "Replies", Account, ["automatic", "reply", "out of office", "vacation", "away", "Abwesenheit"]),
        new("dmarc", "Dmarc", Account, ["dmarc", "spf", "dkim", "report", "bericht", "spoofing", "phishing", "domain", "statistics", "statistik"])
    ];

    private ElementReference closeButton;
    private ElementReference content;
    private readonly SettingsGuard guard = new();
    private ElementReference stayButton;
    private string query = string.Empty;
    private RuleEntry? draft;

    /// <summary>What was asked for while a page had unsaved changes.</summary>
    private Func<Task>? leaving;
    private bool focusesStay;

    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;

    [Inject] private IMailFetchService Fetches { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Close { get; set; }

    /// <summary>Raised after a setting was saved, so that the page behind the dialog follows.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    /// <summary>Name of the page to open first.</summary>
    [Parameter] public string? InitialPage { get; set; }

    /// <summary>A new rule to open in the editor.</summary>
    [Parameter] public RuleEntry? NewRule { get; set; }

    private SettingsPage Current { get; set; } = Catalog[0];

    private SettingsCategory Category => Current.Category;

    /// <summary>What the operator does not offer has no page.</summary>
    private IEnumerable<SettingsPage> Offered => Catalog.Where(page => IsOffered(page.Name, Accounts, Fetches));

    private IEnumerable<SettingsPage> Pages => Offered.Where(page => page.Category == Category);

    private IEnumerable<SettingsPage> SearchResults
    {
        get
        {
            var text = query.Trim();
            return Offered.Where(page => page.SearchTerms.Append(Text[page.Label])
                .Any(term => term.Contains(text, StringComparison.CurrentCultureIgnoreCase)));
        }
    }

    internal static bool IsOffered(string page, IAccountService accounts, IMailFetchService fetches) => page switch
    {
        FetchPage => fetches.IsOffered,
        QuarantinePage => accounts.Own?.Capabilities.Quarantine == true,
        TemporaryPage => accounts.Own?.Capabilities.TemporaryAddresses == true,
        ProtectionPage => accounts.Own?.Capabilities.SpamFilter == true,
        _ => true
    };

    /// <summary>The page a guide means with "Settings > Mail > Rules". What comes after the page is on it, and a category with a single page needs no name for it.</summary>
    internal static string? FindPage(MailText text, string path)
    {
        var parts = path.Split(" > ");
        if (parts.Length < 2 || parts[0] != text["Settings"])
        {
            return null;
        }

        SettingsPage[] pages = [.. Catalog.Where(page => text[page.Category.Label] == parts[1])];
        return parts.Length == 2 || pages.Length == 1 ? pages.FirstOrDefault()?.Name : pages.FirstOrDefault(page => text[page.Label] == parts[2])?.Name;
    }

    protected override void OnInitialized() => (Current, draft) = (Catalog.FirstOrDefault(page => page.Name == InitialPage) ?? Catalog[0], NewRule);

    /// <summary>Only the mail server knows whether there is something to fetch from. The page appears as soon as it has answered.</summary>
    protected override async Task OnInitializedAsync()
    {
        if (Fetches.Current is null && Accounts.Own is not null)
        {
            await Fetches.LoadAsync();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesStay)
        {
            focusesStay = false;
            await stayButton.FocusAsync();
        }

        if (firstRender)
        {
            await closeButton.FocusAsync();
        }
    }

    private Task SelectCategoryAsync(SettingsCategory category) => GoAsync(() =>
    {
        Current = Catalog.First(page => page.Category == category);
        return Task.CompletedTask;
    });

    /// <summary>Rules, automatic replies and forwarding belong to one mailbox. The page begins anew with those of another one.</summary>
    private Task SelectRulesAsync(Guid accountId) => GoAsync(() =>
    {
        Filters.SelectAccount(accountId);
        return Task.CompletedTask;
    });

    private Task OpenPageAsync(string name) => SelectPageAsync(Catalog.First(page => page.Name == name));

    private Task CloseAsync() => GoAsync(Close.InvokeAsync);

    /// <summary>Goes somewhere else, unless something would be lost. Then it asks first.</summary>
    private Task GoAsync(Func<Task> go)
    {
        if (!guard.IsDirty)
        {
            leaving = null;
            return go();
        }

        (leaving, focusesStay) = (go, true);
        return Task.CompletedTask;
    }

    private Task LeaveAsync()
    {
        var go = leaving!;
        (leaving, guard.IsDirty) = (null, false);
        return go();
    }

    private Task SelectPageAsync(SettingsPage page) => GoAsync(async () =>
    {
        Current = page;
        await content.FocusAsync();
    });

    private Task SelectResultAsync(SettingsPage page) => GoAsync(() =>
    {
        query = string.Empty;
        Current = page;
        return Task.CompletedTask;
    });

    private Task CloseOnEscape(KeyboardEventArgs args) =>
        args.Key == "Escape" ? CloseAsync() : Task.CompletedTask;

    /// <param name="Label">Resource key.</param>
    private sealed record SettingsCategory(string Name, string Label, string Icon);

    /// <param name="Label">Resource key.</param>
    private sealed record SettingsPage(string Name, string Label, SettingsCategory Category, IReadOnlyList<string> SearchTerms);
}
