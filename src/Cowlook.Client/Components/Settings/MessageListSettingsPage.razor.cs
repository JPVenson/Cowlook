using System.Globalization;
using Cowlook.Client.Core;
using Microsoft.AspNetCore.Components;
namespace Cowlook.Client.Components.Settings;
public partial class MessageListSettingsPage
{
    [Inject] private IMailService Store { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }
    private async Task SetDensityAsync(string value) { await Store.SetDensityAsync(value); await Changed.InvokeAsync(); }
    private async Task SetLeadingAsync(string value) { await Store.SetLeadingElementAsync(value); await Changed.InvokeAsync(); }
    private async Task SetPreviewLinesAsync(string value) { await Store.SetPreviewLinesAsync(int.Parse(value, CultureInfo.InvariantCulture)); await Changed.InvokeAsync(); }
    private async Task SetSenderFirstTrue(ChangeEventArgs _) { await Store.SetSenderFirstAsync(true); await Changed.InvokeAsync(); }
    private async Task SetSenderFirstFalse(ChangeEventArgs _) { await Store.SetSenderFirstAsync(false); await Changed.InvokeAsync(); }
}
