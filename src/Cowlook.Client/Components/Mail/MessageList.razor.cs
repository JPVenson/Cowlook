using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web.Virtualization;

namespace Cowlook.Client.Components.Mail;

public sealed partial class MessageList : IDisposable
{
    private static readonly (string Filter, string Key)[] Filters =
        [("all", "All"), ("unread", "Unread"), ("flagged", "Flagged"), ("toMe", "FilterToMe"), ("attachments", "FilterAttachments"), ("invitations", "FilterInvitations")];
    private static readonly (string By, string Key)[] Sorts =
        [("receivedAt", "SortDate"), ("from", "SortFrom"), ("subject", "SortSubject"), ("size", "SortSize"), ("importance", "SortImportance")];

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<MessageRow> Opened { get; set; }
    [Parameter] public EventCallback<Guid> DragStarted { get; set; }

    private Virtualize<ListEntry>? rows;
    private ElementReference title;
    private (Guid?, ListView, bool) listKey;

    /// <summary>More hits of the same search are no other list.</summary>
    private (Guid?, ListView, bool) KeyOfList => (Mail.Folder?.Id, Mail.View with { IsInBody = false }, Mail.HasConversations);

    private bool ShowsRecipients => Mail.Folder?.Role is "sent" or "drafts";

    /// <summary>Only a first guess. The list measures its rows.</summary>
    private float RowHeight => (Settings.Density, Settings.PreviewLines) switch
    {
        ("compact", > 0) => 72, ("compact", _) => 54, ("roomy", > 0) => 98, ("roomy", _) => 78, (_, > 0) => 86, _ => 66
    };

    private IReadOnlyList<MenuItem> FilterItems =>
        [.. Filters.Select(entry => new MenuItem($"mail.filter.{entry.Filter}", Text[entry.Key], () => FilterAsync(entry.Filter), IsChecked: Mail.View.Filter == entry.Filter))];

    private IReadOnlyList<MenuItem> SortItems =>
    [
        .. Sorts.Select(entry => new MenuItem($"mail.sort.{entry.By}", Text[entry.Key], () => Mail.ShowAsync(Mail.View with { SortBy = entry.By }), IsChecked: Mail.View.SortBy == entry.By)),
        new("mail.sort.descending", Text["SortNewest"], () => Mail.ShowAsync(Mail.View with { IsDescending = true }), IsChecked: Mail.View.IsDescending, StartsGroup: true),
        new("mail.sort.ascending", Text["SortOldest"], () => Mail.ShowAsync(Mail.View with { IsDescending = false }), IsChecked: !Mail.View.IsDescending),
        new("mail.conversations", Text["ShowConversations"], () => ToggleConversationsAsync(!Settings.Conversations), IsChecked: Settings.Conversations, StartsGroup: true)
    ];

    public ValueTask FocusTitleAsync() => title.FocusAsync();

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Mail.ListChanged -= ReadAgain;
        Reading.Changed -= Refresh;
        Selection.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Mail.ListChanged += ReadAgain;
        Reading.Changed += Refresh;
        Selection.Changed += Refresh;
        listKey = KeyOfList;
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private void ReadAgain() => _ = InvokeAsync(async () =>
    {
        // Another folder or another order starts at the top, with a list of its own.
        var key = KeyOfList;
        if (key != listKey)
        {
            listKey = key;
        }
        else if (rows is not null)
        {
            await rows.RefreshDataAsync();
        }

        StateHasChanged();
    });

    private async ValueTask<ItemsProviderResult<ListEntry>> ReadAsync(ItemsProviderRequest request)
    {
        var (entries, total) = await Mail.ReadAsync(request.StartIndex, Math.Max(1, request.Count), request.CancellationToken);
        return new(entries, total);
    }

    /// <summary>In which folder a hit lies, if that is not clear anyway.</summary>
    private string? PlaceOf(MessageRow row) =>
        Mail.IsAcrossFolders && Mail.Folders.FirstOrDefault(folder => folder.Id == row.Message.FolderId) is { } folder ? Text.FolderName(folder) : null;

    private async Task SearchInAsync(bool isEverywhere)
    {
        await Mail.ShowAsync(Mail.View with { IsEverywhere = isEverywhere, IsInBody = false });
        Mail.ExtendSearch();
    }

    private Task FilterAsync(string value) => Mail.ShowAsync(Mail.View with { Filter = value });

    private async Task ToggleConversationsAsync(bool isOn)
    {
        await Settings.SetConversationsAsync(isOn);
        await Mail.SetConversationsAsync(Settings.Conversations);
    }

    private void Select(Guid rowId, bool isRange)
    {
        if (isRange)
        {
            Selection.ExtendTo(rowId);
        }
        else
        {
            Selection.Toggle(rowId);
        }
    }

    private void ToggleAll(ChangeEventArgs args)
    {
        if (args.Value is true)
        {
            Selection.SelectAll();
        }
        else
        {
            Selection.Clear();
        }
    }
}
