using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class MessageListSettingsPage
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    private string PreviewLines => Settings.PreviewLines.ToString(CultureInfo.InvariantCulture);

    private async Task SetDensityAsync(string value)
    {
        await Settings.SetDensityAsync(value);
        await Changed.InvokeAsync();
    }

    private async Task SetLeadingElementAsync(string value)
    {
        await Settings.SetLeadingElementAsync(value);
        await Changed.InvokeAsync();
    }

    private async Task SetPreviewLinesAsync(string value)
    {
        await Settings.SetPreviewLinesAsync(int.Parse(value, CultureInfo.InvariantCulture));
        await Changed.InvokeAsync();
    }

    private async Task SetSenderFirstAsync(bool value)
    {
        await Settings.SetSenderFirstAsync(value);
        await Changed.InvokeAsync();
    }
}
