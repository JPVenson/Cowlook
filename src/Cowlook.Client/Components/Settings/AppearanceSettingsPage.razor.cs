using Cowlook.Client.Core;
using Microsoft.AspNetCore.Components;
namespace Cowlook.Client.Components.Settings;
public partial class AppearanceSettingsPage
{
    [Inject] private IMailService Store { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }
    private async Task SetThemeAsync(string value) { await Store.SetThemeAsync(value); await Changed.InvokeAsync(); }
}
