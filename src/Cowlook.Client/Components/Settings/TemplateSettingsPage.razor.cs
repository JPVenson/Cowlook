using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Texts somebody writes again and again (specs/ui-03, section 8.7).</summary>
public sealed partial class TemplateSettingsPage : IDisposable
{
    [Inject] private ISenderService Senders { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public void Dispose() => Senders.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Senders.Changed += Refresh;
        return Senders.LoadAsync();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
