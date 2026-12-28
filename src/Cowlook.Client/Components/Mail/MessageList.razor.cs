using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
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

    /// <summary>Applies to the ticked rows if the row under the pointer is one of them. The page decides which row comes next.</summary>
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    /// <summary>Applies to one row, whatever is ticked or open.</summary>
    [Parameter] public EventCallback<(Guid RowId, MessageAction Action)> ActOn { get; set; }

    /// <summary>Somebody wants to answer or forward a message.</summary>
    [Parameter] public EventCallback<DraftSeed> Write { get; set; }

    [Parameter] public EventCallback<MessageSummary> CreateRule { get; set; }

    private Virtualize<ListEntry>? rows;
    private ElementReference title;
    private OpenMenuState? menu;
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

    private void OpenMenu(MessageRow row, MouseEventArgs args)
    {
        var isMany = Selection.RowIds.Contains(row.RowId) && Selection.RowIds.Count > 1;
        var message = row.Message;
        var isUnread = row.Thread is { } thread ? thread.UnreadCount > 0 : message.IsUnread;
        var (isFlagged, isPinned) = (row.Thread?.IsFlagged ?? message.IsFlagged, row.Thread?.IsPinned ?? message.IsPinned);
        menu = new(args.ClientX, args.ClientY,
        [
            .. isMany ? Array.Empty<MenuItem>() :
            [
                new("mail.reply", Text["Reply"], () => Write.InvokeAsync(new("reply", message.Id)), "reply"),
                new("mail.replyAll", Text["ReplyAll"], () => Write.InvokeAsync(new("replyAll", message.Id)), "replyAll"),
                new("mail.forward", Text["Forward"], () => Write.InvokeAsync(new("forward", message.Id)), "forward")
            ],
            new("mail.markRead", Text[isUnread ? "MarkRead" : "MarkUnread"], () => ActAsync(row, new("setRead", isUnread)), "mail", StartsGroup: !isMany),
            new("mail.flag", Text[isFlagged ? "Unflag" : "Flag"], () => ActAsync(row, new("setFlagged", !isFlagged)), "flag"),
            new("mail.pin", Text[isPinned ? "Unpin" : "Pin"], () => ActAsync(row, new("setPinned", !isPinned)), "pin"),
            new("mail.archive", Text["Archive"], () => ActAsync(row, new("archive")), "archive", StartsGroup: true),
            new("mail.trash", Text["Delete"], () => ActAsync(row, new("delete")), "trash"),
            new("mail.move", $"{Text["MoveTo"]}…", () => ChooseFolder(row, args), "move"),
            Mail.Folder?.Role == "junk" ? new("mail.notJunk", Text["NotJunk"], () => ActAsync(row, new("markNotJunk")), "inbox") : new("mail.junk", Text["MarkJunk"], () => ActAsync(row, new("markJunk")), "junk"),
            .. isMany ? Array.Empty<MenuItem>() : [new("mail.message.rule", Text["CreateRule"], () => CreateRule.InvokeAsync(message), "filter", IsDisabled: message.From is null, StartsGroup: true)]
        ]);
    }

    private Task ChooseFolder(MessageRow row, MouseEventArgs args)
    {
        menu = new(args.ClientX, args.ClientY, [.. Mail.Folders.Where(folder => folder.IsSelectable && folder.Id != row.Message.FolderId)
            .Select(folder => new MenuItem("mail.move.to", Text.FolderName(folder), () => ActAsync(row, new("move", FolderId: folder.Id)), folder.Role ?? "folder"))]);
        return Task.CompletedTask;
    }

    private Task ActAsync(MessageRow row, MessageAction action) =>
        Selection.RowIds.Contains(row.RowId) || row.RowId == Reading.RowId ? Act.InvokeAsync(action) : ActOn.InvokeAsync((row.RowId, action));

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

    private sealed record OpenMenuState(double Left, double Top, IReadOnlyList<MenuItem> Items);
}
