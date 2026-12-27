using Cowlook.Client.Core;
using Microsoft.AspNetCore.Components;
namespace Cowlook.Client.Components.Settings;
public partial class LanguageSettingsPage
{
    [Inject] private IMailService Store { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }
    private async Task SetLanguageAsync(string value) { await Store.SetLanguageAsync(value); await Changed.InvokeAsync(); }
}
