using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Shell;

/// <summary>
/// The frame around every page. It stays while somebody goes from one part of the application to another, so the connection to
/// the server and everything the services hold stay as well. A page fills the sections <c>search</c> and <c>overlay</c>.
/// </summary>
public sealed partial class Shell : IDisposable
{
    private readonly ShellContext context;
    private bool showsSettings;
    private string? settingsPage;
    private RuleEntry? newRule;
    private bool focusesSettingsButton;
    private ElementReference settingsButton;

    public Shell() => context = new(OpenSettings, Refresh);

    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ILiveService Live { get; set; } = default!;
    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private MailText Text { get; set; } = new("auto", fallback: "en");

    public void Dispose()
    {
        Settings.Changed -= Refresh;
        Live.ConnectionChanged -= Refresh;
    }

    protected override Task OnInitializedAsync()
    {
        Settings.Changed += Refresh;
        Live.ConnectionChanged += Refresh;
        return LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesSettingsButton)
        {
            focusesSettingsButton = false;
            await settingsButton.FocusAsync();
        }
    }

    private async Task LoadAsync()
    {
        await Session.LoadAsync();
        FollowSettings();
        if (Session.IsReady)
        {
            // For as long as the tab is open. It ends together with the session.
            _ = Live.RunAsync();
            await Outbox.LoadAsync();
        }
    }

    private void Refresh() => _ = InvokeAsync(() =>
    {
        FollowSettings();
        StateHasChanged();
    });

    private void FollowSettings()
    {
        // The same object as long as nothing changes, because everything below renders anew for another one.
        var fallback = Session.Ui.Cultures?[0] ?? "en";
        Text = Text.IsFor(Settings.Language, fallback) ? Text : new(Settings.Language, fallback);
    }

    private void OpenSettings(string? page, RuleEntry? rule)
    {
        (showsSettings, settingsPage, newRule) = (true, page, rule);
        StateHasChanged();
    }

    private void CloseSettings() => (showsSettings, focusesSettingsButton) = (false, true);

    private async Task OpenDraftAsync(Guid draftId)
    {
        if (!ModuleBar.IsMail(Navigation))
        {
            Navigation.NavigateTo("mail");
        }

        await Compose.ParkAsync();
        await Compose.OpenAsync(draftId);
    }
}
