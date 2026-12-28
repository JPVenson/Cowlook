using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>
/// Drafts the mail server does not take, for example because the mailbox is full. They are in no folder, so they have to be in reach
/// here (specs/ui-03, section 11.3).
/// </summary>
public sealed partial class UncopiedDrafts : IDisposable
{
    private const int Shown = 5;

    private IReadOnlyList<Draft> drafts = [];
    private ITimer? timer;

    [Inject] private IComposeService Compose { get; set; } = default!;
    [Inject] private ILiveService Live { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Opened { get; set; }

    public void Dispose()
    {
        Live.ChangeReceived -= Follow;
        timer?.Dispose();
    }

    protected override Task OnInitializedAsync()
    {
        Live.ChangeReceived += Follow;

        // A copy that does not come tells nobody.
        timer = Clock.CreateTimer(_ => _ = InvokeAsync(LoadAsync), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        return LoadAsync();
    }

    private void Follow(ChangeEvent change)
    {
        if (change.Type == StateTypes.Draft)
        {
            _ = InvokeAsync(LoadAsync);
        }
    }

    private async Task LoadAsync()
    {
        drafts = await Compose.FindOnlyHereAsync();
        StateHasChanged();
    }
}
