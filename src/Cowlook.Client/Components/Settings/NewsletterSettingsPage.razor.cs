using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Everybody who sends newsletters, and how to get rid of them (specs/ui-04, section 6.2).</summary>
public sealed partial class NewsletterSettingsPage : IDisposable
{
    /// <summary>For senders who cannot be left with one click.</summary>
    private readonly Dictionary<string, UnsubscribeOption> ways = [];

    /// <summary>Names of the texts that say what has happened.</summary>
    private readonly Dictionary<string, string> notes = [];
    private Guid account;
    private string? busy;

    [Inject] private ICleanUpService CleanUps { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    public void Dispose() => CleanUps.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        CleanUps.Changed += Refresh;
        return ShowAsync(Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty);
    }

    private Task ShowAsync(Guid accountId)
    {
        account = accountId;
        return CleanUps.LoadNewslettersAsync(accountId);
    }

    private Task LeaveAsync(Newsletter item) => RunAsync(item, async () =>
    {
        switch (await CleanUps.FindWayOutAsync(item))
        {
            case null:
                notes[item.Address] = "Newsletters.noWay";
                break;
            case { Kind: "oneClick" }:
                if (await Shell.ConfirmAsync(Text.Format("UnsubscribeQuestion", item.Name ?? item.Address), Text["UnsubscribeHint"], Text["Unsubscribe"]))
                {
                    notes[item.Address] = await Reading.UnsubscribeAsync(item.LatestId) ? "Unsubscribed" : "Newsletters.failed";
                }

                break;
            case var way:
                // The person does the rest, in a message or on the page of the sender.
                ways[item.Address] = way;
                break;
        }
    });

    private Task DeleteAsync(Newsletter item) => RunAsync(item, async () =>
    {
        if (await Shell.ConfirmAsync(Text.Format("SweepQuestion", item.Name ?? item.Address), Text["Newsletters.deleteHint"], Text["Delete"]))
        {
            await Mail.DeleteAllFromAsync(item.Address, account);
            await CleanUps.LoadNewslettersAsync(account);
        }
    });

    private Task BlockAsync(Newsletter item) => RunAsync(item, async () =>
    {
        if (await Shell.ConfirmAsync(Text.Format("BlockQuestion", item.Address), Text["Newsletters.blockHint"], Text["Block"]))
        {
            Filters.SelectAccount(account);
            if (await Filters.BlockSenderAsync(item.Address, Text["BlockedSenders"]))
            {
                notes[item.Address] = "Newsletters.blocked";
            }
            else
            {
                // The page of the rules says what is in the way, for example a filter of another program.
                Shell.OpenSettings("rules");
            }
        }
    });

    private async Task RunAsync(Newsletter item, Func<Task> work)
    {
        busy = item.Address;
        await work();
        busy = null;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
