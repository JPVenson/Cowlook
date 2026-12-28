using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class AppearanceSettingsPage
{
    private static readonly string[] Accents = ["blue", "teal", "green", "purple", "red", "orange", "graphite"];

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    private async Task SetThemeAsync(string value)
    {
        await Settings.SetThemeAsync(value);
        await Changed.InvokeAsync();
    }
}
