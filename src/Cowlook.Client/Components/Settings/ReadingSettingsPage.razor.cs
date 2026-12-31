using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

public sealed partial class ReadingSettingsPage
{
    private static readonly (string Value, string Label)[] ReadChoices = [("immediately", "ReadImmediately"), ("delayed", "ReadDelayed"), ("never", "ReadNever")];
    private static readonly (string Value, string Label)[] RemovalChoices = [("next", "RemovalNext"), ("previous", "RemovalPrevious"), ("list", "RemovalList")];

    private static readonly (string Value, string Label)[] ReceiptChoices = [("ask", "ReceiptsAsk"), ("always", "ReceiptsAlways"), ("never", "ReceiptsNever")];

    private IReadOnlyList<string> trusted = [];
    private string address = "";
    private bool hasFailed;

    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback Changed { get; set; }

    protected override async Task OnInitializedAsync() => trusted = await Reading.ListTrustedSendersAsync();

    private async Task DistrustAsync(string address)
    {
        await Reading.DistrustSenderAsync(address);
        trusted = await Reading.ListTrustedSendersAsync();
    }

    private async Task TrustAsync()
    {
        hasFailed = !await Reading.TrustSenderAsync(address.Trim());
        if (!hasFailed)
        {
            address = "";
        }

        trusted = await Reading.ListTrustedSendersAsync();
    }

    private async Task DistrustAllAsync()
    {
        if (await Shell.ConfirmAsync(Text["TrustedRemoveAllQuestion"], Text["TrustedRemoveAllHint"], Text["TrustedRemoveAll"]))
        {
            await Reading.DistrustAllAsync();
            trusted = await Reading.ListTrustedSendersAsync();
        }
    }

    private async Task SetReadingPositionAsync(string value)
    {
        await Settings.SetReadingPositionAsync(value);
        await Changed.InvokeAsync();
    }
}
