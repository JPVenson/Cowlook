using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Settings;

public sealed partial class SettingsDialog
{
    private static readonly SettingsCategory Account = new("account", "SettingsAccounts", Icon: "person");
    private static readonly SettingsCategory General = new("general", "SettingsGeneral", Icon: "settings");
    private static readonly SettingsCategory MailCategory = new("mail", "Mail", Icon: "mail");
    private static readonly SettingsCategory[] Categories = [Account, General, MailCategory];

    private static readonly SettingsPage[] Catalog =
    [
        new("list", "Mail", MailCategory, ["list", "density", "sender", "preview"]),
        new("reading", "SettingsReading", MailCategory, ["reading", "pane", "position"]),
        new("compose", "SettingsCompose", MailCategory, ["compose", "signature", "signatur", "sender", "absender", "undo", "bcc", "reply"]),
        new("appearance", "SettingsAppearance", General, ["theme", "light", "dark"]),
        new("language", "Language", General, ["language", "culture", "date"]),
        new("account", "SettingsAccount", Account, ["account", "profile"])
    ];

    private ElementReference closeButton;
    private ElementReference content;
    private string query = string.Empty;

    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Close { get; set; }

    /// <summary>The page to begin with, or null for the first.</summary>
    [Parameter] public string? Page { get; set; }

    /// <summary>Raised after a setting was saved, so that the page behind the dialog follows.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    private SettingsPage Current { get; set; } = Catalog[0];

    private SettingsCategory Category => Current.Category;

    private IEnumerable<SettingsPage> Pages => Catalog.Where(page => page.Category == Category);

    private IEnumerable<SettingsPage> SearchResults
    {
        get
        {
            var text = query.Trim();
            return Catalog.Where(page => page.SearchTerms.Append(Text[page.Label])
                .Any(term => term.Contains(text, StringComparison.CurrentCultureIgnoreCase)));
        }
    }

    protected override void OnInitialized() => Current = Catalog.FirstOrDefault(page => page.Name == Page) ?? Catalog[0];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await closeButton.FocusAsync();
        }
    }

    private void SelectCategory(SettingsCategory category) => Current = Catalog.First(page => page.Category == category);

    private async Task SelectPageAsync(SettingsPage page)
    {
        Current = page;
        await content.FocusAsync();
    }

    private void SelectResult(SettingsPage page)
    {
        query = string.Empty;
        Current = page;
    }

    private Task CloseOnEscape(KeyboardEventArgs args) =>
        args.Key == "Escape" ? Close.InvokeAsync() : Task.CompletedTask;

    /// <param name="Label">Resource key.</param>
    private sealed record SettingsCategory(string Name, string Label, string Icon);

    /// <param name="Label">Resource key.</param>
    private sealed record SettingsPage(string Name, string Label, SettingsCategory Category, IReadOnlyList<string> SearchTerms);
}
