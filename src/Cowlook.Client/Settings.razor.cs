using System.Globalization;
using Cowlook.Client.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client;

public partial class Settings
{
    [Inject] private IMailService Store { get; set; } = default!;


    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Close { get; set; }
    [Parameter] public EventCallback Changed { get; set; }
    [Parameter] public string InitialPage { get; set; } = "list";

    private ElementReference closeButton, content;
    private string category = "mail", selectedPage = "list", query = string.Empty;
    private IEnumerable<SettingPage> Pages => category switch
    {
        "account" => [new("account", "SettingsAccount")],
        "general" => [new("appearance", "SettingsAppearance"), new("language", "Language")],
        _ => [new("list", "Mail"), new("reading", "SettingsReading")]
    };
    private string CategoryTitle => category switch { "account" => "SettingsAccounts", "general" => "SettingsGeneral", _ => "Mail" };
    private IEnumerable<SearchPage> SearchResults => SearchCatalog.Where(item => item.SearchTerms.Any(term => term.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase)) || Text[item.Label].Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase));
    private static readonly SearchPage[] SearchCatalog =
    [
        new("account", "SettingsAccount", "SettingsAccounts", ["account", "profile"]), new("appearance", "SettingsAppearance", "SettingsGeneral", ["theme", "light", "dark"]), new("language", "Language", "SettingsGeneral", ["language", "culture", "date"]), new("list", "Mail", "Mail", ["list", "density", "sender", "preview"]), new("reading", "SettingsReading", "Mail", ["reading", "pane", "position"])
    ];
    protected override void OnParametersSet()
    {
        if (selectedPage == "list" && InitialPage is "account" or "language" or "appearance" or "reading") selectedPage = InitialPage;
        category = selectedPage is "account" ? "account" : selectedPage is "appearance" or "language" ? "general" : "mail";
    }
    protected override async Task OnAfterRenderAsync(bool firstRender) { if (firstRender) await closeButton.FocusAsync(); }
    private void SelectCategory(string value) { category = value; selectedPage = Pages.First().Page; }
    private void SelectAccount() => SelectCategory("account");
    private void SelectGeneral() => SelectCategory("general");
    private void SelectMail() => SelectCategory("mail");
    private async Task SelectPage(string value) { selectedPage = value; await content.FocusAsync().AsTask(); }
    private void SelectResult(SearchPage item) { query = string.Empty; category = item.Category == "SettingsAccounts" ? "account" : item.Category == "SettingsGeneral" ? "general" : "mail"; selectedPage = item.Page; }
    private Task CloseOnEscape(KeyboardEventArgs args) => args.Key == "Escape" ? Close.InvokeAsync() : Task.CompletedTask;
    private async Task SetThemeAsync(string value) { await Store.SetThemeAsync(value); await Changed.InvokeAsync(); }
    private async Task SetDensityAsync(string value) { await Store.SetDensityAsync(value); await Changed.InvokeAsync(); }
    private async Task SetLanguageAsync(string value) { await Store.SetLanguageAsync(value); await Changed.InvokeAsync(); }
    private async Task SetLeadingAsync(string value) { await Store.SetLeadingElementAsync(value); await Changed.InvokeAsync(); }
    private async Task SetPreviewLinesAsync(string value) { await Store.SetPreviewLinesAsync(int.Parse(value, CultureInfo.InvariantCulture)); await Changed.InvokeAsync(); }
    private async Task SetSenderFirstAsync(bool value) { await Store.SetSenderFirstAsync(value); await Changed.InvokeAsync(); }
    private Task SetSenderFirstTrue(ChangeEventArgs _) => SetSenderFirstAsync(true);
    private Task SetSenderFirstFalse(ChangeEventArgs _) => SetSenderFirstAsync(false);
    private async Task SetRowLayoutAsync(string value) { await Store.SetRowLayoutAsync(value); await Changed.InvokeAsync(); }
    private async Task SetReadingPositionAsync(string value) { await Store.SetReadingPositionAsync(value); await Changed.InvokeAsync(); }
    private sealed record SettingPage(string Page, string Label);
    private sealed record SearchPage(string Page, string Label, string Category, IReadOnlyList<string> SearchTerms);

}
