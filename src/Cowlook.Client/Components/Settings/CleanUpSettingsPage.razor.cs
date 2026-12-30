using System.Globalization;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>What the server clears away once a day (specs/ui-04, section 6.2).</summary>
public sealed partial class CleanUpSettingsPage : IDisposable
{
    private static readonly int[] Ages = [7, 14, 30, 60, 90, 180, 365, 730];
    private Guid account;
    private Guid folder;
    private int days = 30;
    private bool isBusy;

    [Inject] private ICleanUpService CleanUps { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    /// <summary>The trash and the junk folder come first, because most people mean them.</summary>
    private IReadOnlyList<FolderSummary> Folders => [.. Mail.Folders.Where(entry => entry.AccountId == account && entry is { IsShared: false, IsSelectable: true } && entry.Role is not ("drafts" or "snoozed"))
        .OrderBy(entry => entry.Role switch { "trash" => 0, "junk" => 1, _ => 2 })];

    private bool IsForGood => Folders.FirstOrDefault(entry => entry.Id == folder)?.Role is "trash" or "junk";

    public void Dispose() => CleanUps.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        CleanUps.Changed += Refresh;
        return ShowAsync(Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty);
    }

    private Task ShowAsync(Guid accountId)
    {
        account = accountId;
        folder = Folders is [var first, ..] ? first.Id : Guid.Empty;
        return CleanUps.LoadAsync(accountId);
    }

    private string NameOf(CleanUp item) => (Mail.Folders.FirstOrDefault(entry => entry.Id == item.FolderId) is { } found ? Text.FolderName(found) : "") + (item.Sender is { } sender ? $" · {sender}" : "");

    private string Describe(CleanUp item) => item.Kind == "newest" ? Text["CleanUps.keepsNewest"] : Text.Format("CleanUps.older", item.Days);

    private async Task AddAsync()
    {
        var name = Folders.First(entry => entry.Id == folder) is var chosen ? Text.FolderName(chosen) : "";
        if (await Shell.ConfirmAsync(Text.Format("CleanUps.question", name), Text.Format(IsForGood ? "CleanUps.questionForGood" : "CleanUps.questionToTrash", days), Text["Add"]))
        {
            isBusy = true;
            await CleanUps.AddAsync(account, new(folder, "older", Days: days));
            isBusy = false;
        }
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
