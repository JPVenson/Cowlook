using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class ReadingSettingsPage
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    private async Task SetReadingPositionAsync(string value)
    {
        await Settings.SetReadingPositionAsync(value);
        await Changed.InvokeAsync();
    }
}
