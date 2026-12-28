using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>The messages somebody has begun and left for a moment.</summary>
public sealed partial class ComposeTabs : IDisposable
{
    [Inject] private IComposeService Compose { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<ComposeSession> Activated { get; set; }

    public void Dispose() => Compose.Changed -= Refresh;

    protected override void OnInitialized() => Compose.Changed += Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
