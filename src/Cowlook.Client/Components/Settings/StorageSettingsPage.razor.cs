using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>How full the mailbox is, what fills it, and the two folders that can be emptied without a loss.</summary>
public sealed partial class StorageSettingsPage
{
    private MailboxStorage? storage;
    private bool isLoading = true;
    private Guid account;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private IEnumerable<(FolderSummary Folder, FolderStorage Size)> Rows => storage!.Folders
        .Select(size => (Folder: Mail.Folders.FirstOrDefault(folder => folder.Id == size.FolderId), size)).Where(row => row.Folder is not null).Select(row => (row.Folder!, row.size));

    protected override Task OnInitializedAsync() => ShowAsync(Mail.Folder?.AccountId ?? Accounts.Own?.Id ?? Guid.Empty);

    private Task ShowAsync(Guid accountId)
    {
        account = accountId;
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        storage = await Mail.GetStorageAsync(account);
        isLoading = false;
    }

    private async Task EmptyAsync(FolderSummary folder)
    {
        if (await Shell.ConfirmAsync(Text["EmptyFolder"], Text.Format("EmptyFolderForGood", Text.FolderName(folder)), Text["EmptyFolder"]))
        {
            await Mail.EmptyFolderAsync(folder.Id);
            await LoadAsync();
        }
    }
}
