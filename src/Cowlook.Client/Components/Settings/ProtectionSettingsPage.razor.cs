using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>What the mail server does with mail before it reaches the mailbox (specs/ui-04, section 12.6b). Every choice takes effect at once.</summary>
public sealed partial class ProtectionSettingsPage : IDisposable
{
    private static readonly string[] Often = ["never", "hourly", "daily", "weekly"];
    private static readonly string[] Kinds = ["refused", "junk", "all"];

    private string sender = "", listing = "trust";
    private bool isBusy;

    [Inject] private IProtectionService Protection { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    public void Dispose() => Protection.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        Protection.Changed += Refresh;
        return Protection.LoadAsync();
    }

    /// <summary>Numbers of their own can only be left here, not chosen.</summary>
    private static IEnumerable<string> Choices(MailProtection current) =>
        current.Strictness == JunkStrictness.Own ? [JunkStrictness.Own, JunkStrictness.Lenient, JunkStrictness.Usual, JunkStrictness.Strict] : [JunkStrictness.Lenient, JunkStrictness.Usual, JunkStrictness.Strict];

    private string NameOf(FilteredSender item) => item.Pattern.StartsWith("*@", StringComparison.Ordinal) ? Text.Format("Protection.everybodyAt", item.Pattern[2..]) : item.Pattern;

    private async Task AddAsync()
    {
        if (await ChangeAsync(new(Sender: new(sender.Trim(), listing == "trust"))))
        {
            sender = "";
        }
    }

    private async Task<bool> ChangeAsync(MailProtectionPatch patch)
    {
        isBusy = true;
        var isDone = await Protection.ChangeAsync(patch);
        isBusy = false;
        Refresh();
        return isDone;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
