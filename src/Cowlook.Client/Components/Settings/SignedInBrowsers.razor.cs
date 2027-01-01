using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Every browser the person is signed in with, and a way to sign out the others (specs/ui-04, section 12.3).</summary>
public sealed partial class SignedInBrowsers
{
    private IReadOnlyList<SessionEntry>? entries;
    private string? note;
    private bool isLoading = true, isBusy, hasFailed, wantsFocus;
    private ElementReference result;

    [Inject] private ISessionService Session { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (wantsFocus && entries is not null)
        {
            // The button that had the focus is gone with its line.
            wantsFocus = false;
            await result.FocusAsync();
        }
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        entries = await Session.ListSessionsAsync();
        isLoading = false;
    }

    private async Task EndAsync(SessionEntry entry)
    {
        (isBusy, note) = (true, null);
        var isEnded = await Session.EndSessionAsync(entry.Id);
        (isBusy, hasFailed, wantsFocus) = (false, !isEnded, true);
        note = isEnded ? Text.Format("Browsers.ended", NameOf(entry)) : Text["UpdateError"];
        if (isEnded)
        {
            entries = entries?.Where(other => other.Id != entry.Id).ToArray();
        }
    }

    private string NameOf(SessionEntry entry) => entry switch
    {
        // Signed in before cowlook took note of it.
        { Browser: null } => Text["Browsers.unknown"],
        { System: { } system } => Text.Format($"Browsers.on.{system}", Text[$"Browsers.name.{entry.Browser}"]),
        _ => Text[$"Browsers.name.{entry.Browser}"]
    };

    private string TimesOf(SessionEntry entry) => entry.IsCurrent
        ? Text.Format("Browsers.since", Show(entry.SignedInAt))
        : Text.Format("Browsers.used", Show(entry.SignedInAt), Show(entry.LastUsedAt));

    private string Show(DateTimeOffset time) => time.ToLocalTime().ToString("g", Text.Culture);
}
