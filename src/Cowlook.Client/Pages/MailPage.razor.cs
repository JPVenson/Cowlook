using Cowlook.Client.Components.Mail;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Pages;

public sealed partial class MailPage : IAsyncDisposable
{
    private static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan ThinkingPause = TimeSpan.FromMilliseconds(600);

    /// <summary>How long a message has to stay open to count as read, if the person wants that.</summary>
    private static readonly TimeSpan ReadingTime = TimeSpan.FromSeconds(4);

    private int searchNumber;
    private string? panel;
    private bool foldersVisible = true;
    private bool reading;
    private string? readingPosition;
    private Guid? dragged;
    private bool isOverDraft;
    private MessageList? list;
    private ReadingPane? pane;
    private SearchBox? searchBox;
    private ElementReference drawerButton, drawerClose, columns;
    private DotNetObjectReference<MailPage>? reference;
    private ScriptModule? module;
    private Func<ValueTask>? focusAfterRender;

    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ICategoryService Categories { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Inject] private IComposeService Writer { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;

    private string Sizes => string.Concat(
        Settings.Layout.FolderWidth > 0 ? $"--cl-folder-width: {Settings.Layout.FolderWidth}px;" : "",
        Settings.Layout.ListWidth > 0 ? $"--cl-list-width: {Settings.Layout.ListWidth}px;" : "",
        Settings.Layout.ListHeight > 0 ? $"--cl-list-height: {Settings.Layout.ListHeight}px;" : "");

    private bool IsFullView => Settings.ReadingPosition == "hidden";

    /// <summary>Without a message or a form there is nothing to show, and the list has all the room.</summary>
    private bool HasPane => Reading.RowId is not null || Writer.Active is not null;

    /// <summary>Where there is no room for both, the message or the form is shown in place of the list.</summary>
    private bool IsReading => reading || Writer.Active is not null;

    public async ValueTask DisposeAsync()
    {
        Mail.Changed -= Refresh;
        Settings.Changed -= Refresh;
        Writer.Changed -= Refresh;
        Reading.Changed -= Refresh;
        Shell.Leave(this);
        Shell.Report(null);
        Shell.Cover(this, false);
        reference?.Dispose();
        if (module is not null)
        {
            await module.DisposeAsync();
        }
    }

    /// <summary>Somebody has let go of the line between two panes.</summary>
    /// <param name="name">One of <c>folderWidth</c>, <c>listWidth</c>, <c>listHeight</c>.</param>
    /// <param name="size">In pixels, or 0 to leave it to cowlook again.</param>
    [JSInvokable]
    public Task ResizeAsync(string name, int size) => Settings.SetLayoutAsync(name switch
    {
        "folderWidth" => new(FolderWidth: size),
        "listWidth" => new(ListWidth: size),
        _ => new(ListHeight: size)
    });

    /// <summary>
    /// The first click of a double click has opened the pane, and the second one was not on the row any more, because the list got smaller.
    /// </summary>
    [JSInvokable]
    public Task OpenWindowAsync(Guid rowId) =>
        Mail.LoadedRows.FirstOrDefault(row => row.RowId == rowId) is { } row && list is not null ? list.OpenWindowAsync(row) : Task.CompletedTask;

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Settings.Changed += Refresh;
        Writer.Changed += Refresh;
        Reading.Changed += Refresh;
        Shell.Enter(this, ShortcutAsync, openMessage: OpenNotifiedAsync);
        reading = Reading.RowId is not null;
        readingPosition = Settings.ReadingPosition;
    }

    protected override Task OnInitializedAsync()
    {
        var wanted = Shell.WantedMessage;
        Shell.WantedMessage = null;
        return wanted is null ? Task.CompletedTask : OpenNotifiedAsync(wanted);
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        Shell.Cover(this, panel is not null);
        if (firstRender)
        {
            reference = DotNetObjectReference.Create(this);
            module = new(Script, "./Pages/MailPage.razor.js");
            await module.RunAsync("watch", columns, reference);
        }

        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private void Refresh() => _ = InvokeAsync(() =>
    {
        if (readingPosition != Settings.ReadingPosition)
        {
            // A message opened in the old place would otherwise cover the list in the new one.
            readingPosition = Settings.ReadingPosition;
            reading = false;
        }

        Shell.Report(Mail.Progress is { } progress ? Text.Format("UpdatingMany", progress.Done.ToString("N0", Text.Culture), progress.Total.ToString("N0", Text.Culture)) : Mail.IsApplyingAction ? Text["Updating"] : Mail.IsRefused ? Text["FolderRefused"] : Mail.HasWriteError ? Text["UpdateError"] : Writer.HasOpenError ? Text["ComposeError"] : null);
        StateHasChanged();
    });

    private async Task OpenAsync(MessageRow row)
    {
        Selection.Clear();
        await Writer.ParkAsync();
        if (Mail.Folder?.Role == "drafts")
        {
            await WriteAsync(new("open", row.Message.Id));
            return;
        }

        reading = true;
        focusAfterRender = () => pane?.FocusSubjectAsync() ?? ValueTask.CompletedTask;
        await Reading.OpenAsync(row);
        await MarkReadAsync(row);
    }

    /// <summary>One message of a conversation that is open in the list.</summary>
    private async Task OpenMessageAsync((MessageRow Row, MessageSummary Message) wanted)
    {
        Selection.Clear();
        await Writer.ParkAsync();
        if (wanted.Message.IsDraft)
        {
            await WriteAsync(new("open", wanted.Message.Id));
            return;
        }

        reading = true;
        await Reading.OpenAsync(wanted.Row, wanted.Message.Id);
        if (wanted.Message.IsUnread && Settings.MarkAsRead == "immediately")
        {
            await Mail.ApplyToMessagesAsync([wanted.Message], new("setRead", true), isByItself: true);
            await Reading.RefreshAsync();
        }
    }

    /// <summary>A message somebody was told about. The list goes to its folder, so that the commands know what is open.</summary>
    private async Task OpenNotifiedAsync(MessageSummary message)
    {
        if (FindRow() is null && (Mail.Folder?.Id != message.FolderId || !Mail.View.IsPlain))
        {
            await SelectFolderAsync(message.FolderId);
        }

        await OpenMessageAsync((FindRow() ?? new(Settings.Conversations ? message.ThreadId : message.Id, message), message));

        MessageRow? FindRow() => Mail.LoadedRows.FirstOrDefault(row => row.Message.Id == message.Id || row.RowId == message.ThreadId);
    }

    private async Task ActOnMessageAsync(MessageSummary message, MessageAction action)
    {
        if (action.Type != "delete" || Mail.Folders.FirstOrDefault(folder => folder.Id == message.FolderId)?.Role is not ("trash" or "junk")
            || await Shell.ConfirmAsync(Text["DeleteForGood"], Text["DeleteForGoodHint"], Text["Delete"]))
        {
            await Mail.ApplyToMessagesAsync([message], action);
            await Reading.RefreshAsync();
        }
    }

    private async Task MarkReadAsync(MessageRow row)
    {
        if (!(row.Thread is { } thread ? thread.UnreadCount > 0 : row.Message.IsUnread) || Settings.MarkAsRead == "never")
        {
            return;
        }

        if (Settings.MarkAsRead == "delayed")
        {
            await Task.Delay(ReadingTime);
            if (Reading.RowId != row.RowId)
            {
                // Only passed by.
                return;
            }
        }

        await Mail.ApplyAsync([row.RowId], new("setRead", true), isByItself: true);
    }

    private void Back()
    {
        reading = false;
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    private async Task CloseMessageAsync()
    {
        var row = Reading.RowId;
        await Writer.ParkAsync();
        Reading.Close();
        reading = false;
        focusAfterRender = () => row is { } id && list is not null ? list.FocusRowAsync(id) : ValueTask.CompletedTask;
    }

    /// <summary>Applies a command to the ticked rows or to the open one. When the open one leaves the list, its neighbour opens.</summary>
    private async Task ActAsync(MessageAction action)
    {
        NoteTarget(action);
        if (Selection.IsWholeList)
        {
            await ActOnListAsync(action);
            return;
        }

        await ActAllAsync([action]);
    }

    /// <summary>Does a quick step.</summary>
    /// <param name="rowId">One row, whatever is ticked or open, or null for these.</param>
    private async Task RunAsync(Guid? rowId, QuickStep step)
    {
        if (Selection.IsWholeList)
        {
            return;
        }

        if (QuickSteps.ToActions(step, Mail.Folders, Categories.Items) is not { } actions || (Mail is { IsAcrossFolders: false, Folder: { } folder } && actions.Any(action => !folder.Allows(action.Type))))
        {
            Shell.Report(Text.Format("QuickSteps.cannot", step.Name));
            return;
        }

        if (rowId is not { } row)
        {
            await ActAllAsync(actions);
        }
        else if (await MayApplyAsync(actions[^1], count: 1))
        {
            await Mail.ApplyAllAsync([row], actions);
        }
    }

    /// <param name="actions">Only the last one can take the messages away.</param>
    private async Task ActAllAsync(IReadOnlyList<MessageAction> actions)
    {
        var action = actions[^1];
        Guid[] ids = Selection.RowIds.Count > 0 ? [.. Selection.RowIds] : Reading.RowId is { } open ? [open] : [];
        if (ids.Length == 0 || !await MayApplyAsync(action, ids.Length))
        {
            return;
        }

        var leaves = action.Type is not ("setRead" or "setFlagged" or "setPinned" or "copy" or "categorize") && Reading.RowId is { } current && ids.Contains(current);
        var direction = Settings.AfterRemoval == "previous" ? -1 : 1;
        var next = leaves && ids.Length == 1 && Settings.AfterRemoval != "list" ? Mail.FindNeighbour(ids[0], direction) ?? Mail.FindNeighbour(ids[0], -direction) : null;
        Selection.Clear();
        await (actions.Count == 1 ? Mail.ApplyAsync(ids, action) : Mail.ApplyAllAsync(ids, actions));
        if (!leaves)
        {
            await Reading.RefreshAsync();
        }
        else if (next is not null && !IsFullView)
        {
            await Reading.OpenAsync(next);
            await MarkReadAsync(next);
        }
        else
        {
            Reading.Close();
            Back();
        }
    }

    /// <summary>So many messages are easily moved by mistake, and nobody can undo that with a click.</summary>
    private async Task ActOnListAsync(MessageAction action)
    {
        var count = Selection.Count;
        var isMark = action.Type is "setRead" or "setFlagged" or "setPinned" or "categorize";
        var number = count.ToString("N0", Text.Culture);
        if (!isMark && !(IsForGood(action)
            ? await MayApplyAsync(action, count)
            : await Shell.ConfirmAsync(Text.Format("ActOnListQuestion", number), Text["ActOnListHint"], Text[action.Type switch { "delete" => "Delete", "archive" => "Archive", "markJunk" => "MarkJunk", "markNotJunk" => "NotJunk", _ => "Move" }])))
        {
            return;
        }

        var (except, until) = (Selection.Except.ToArray(), Selection.MadeAt);
        Selection.Clear();
        if (!isMark)
        {
            Reading.Close();
            Back();
        }

        await Mail.ApplyToListAsync(action, except, until);
    }

    /// <summary>The menu for moving offers the last folders first. Nobody waits for that.</summary>
    private void NoteTarget(MessageAction action)
    {
        if (action is { Type: "move", FolderId: { } folder } && !(Settings.MoveTargets is [var last, ..] && last == folder))
        {
            _ = Settings.SetMoveTargetsAsync(MoveTargets.Note(Settings.MoveTargets, folder));
        }
    }

    private async Task ActOnAsync((Guid RowId, MessageAction Action) wanted)
    {
        NoteTarget(wanted.Action);
        if (await MayApplyAsync(wanted.Action, count: 1))
        {
            await Mail.ApplyAsync([wanted.RowId], wanted.Action);
        }
    }

    /// <summary>What is deleted from Trash or Junk is gone for good, so that is asked first.</summary>
    private async Task<bool> MayApplyAsync(MessageAction action, int count) =>
        !IsForGood(action)
        || await Shell.ConfirmAsync(count == 1 ? Text["DeleteForGood"] : Text.Format("DeleteManyForGood", count), Text["DeleteForGoodHint"], Text["Delete"]);

    private bool IsForGood(MessageAction action) =>
        action.Type == "delete" && (action.IsPermanent || (!Mail.IsAcrossFolders && Mail.Folder?.Role is "trash" or "junk"));

    private void EndDrag() => (dragged, isOverDraft) = (null, false);

    private async Task AttachDroppedAsync()
    {
        var rowId = dragged;
        EndDrag();
        if (rowId is { } id && Mail.FindRow(id) is { } row && Writer.Active is { } session && list is not null)
        {
            await Writer.AttachMessagesAsync(session, list.MessagesOf(row));
        }
    }

    private Task DropAsync(Guid folderId) => folderId == Mail.Folder?.Id ? Task.CompletedTask : ActOnDroppedAsync(new("move", FolderId: folderId));

    private Task LabelDroppedAsync(string keyword) => ActOnDroppedAsync(new("categorize", true, Category: keyword));

    private Task ActOnDroppedAsync(MessageAction action)
    {
        if (dragged is not { } rowId)
        {
            return Task.CompletedTask;
        }

        dragged = null;

        if (!Selection.Contains(rowId))
        {
            Selection.Clear();
            return ActOnAsync((rowId, action));
        }

        return ActAsync(action);
    }

    private Task WriteToAsync(MailAddress person)
    {
        panel = null;
        return WriteAsync(new("new", To: [person]));
    }

    private async Task WriteAsync(DraftSeed seed)
    {
        await Writer.ParkAsync();
        if (seed.Mode is "new" or "open" or "asNew")
        {
            Reading.Close();
        }

        // A new message leaves from the mailbox that is on the screen, unless it is about messages of another one.
        await Writer.OpenAsync(seed is { Mode: "new", AccountId: null, AttachedMessageIds: null } ? seed with { AccountId = Mail.Folder?.AccountId } : seed);
    }

    private async Task ContinueAsync(Guid draftId)
    {
        panel = null;
        await Writer.ParkAsync();
        await Writer.OpenAsync(draftId);
    }

    private async Task ContinueAsync(ComposeSession session)
    {
        if (session == Writer.Active)
        {
            return;
        }

        await Writer.ParkAsync();
        Writer.Activate(session);
    }

    private void EndWriting()
    {
        // On a narrow screen the form had taken the place of the list.
        reading = Reading.RowId is not null;
        focusAfterRender = () => reading ? pane?.FocusSubjectAsync() ?? ValueTask.CompletedTask : list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    private Guid? importsInto;

    private void Import(Guid folder) => (panel, importsInto) = (null, folder);

    private void OpenOutbox() => panel = "Outbox";

    /// <summary>Opens the rule editor with the sender of a message filled in.</summary>
    private void CreateRule(MessageSummary message)
    {
        if (message.From is { } sender)
        {
            Filters.SelectAccount(message.AccountId);
            Shell.OpenSettings("rules", new(Text.Format("MessagesFrom", sender.Name ?? sender.Address), true, "all", [new(RuleConditionTypes.From, Addresses: [sender.Address])], [],
                [new(RuleActionTypes.MoveToFolder)], StopProcessing: true));
        }
    }

    private void OpenFolders()
    {
        panel = "Folders";
        focusAfterRender = () => drawerClose.FocusAsync();
    }

    private void Close()
    {
        focusAfterRender = panel == "Folders" ? () => drawerButton.FocusAsync() : () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        panel = null;
    }

    private void CloseOnEscape(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            Close();
        }
    }

    private Task SelectFolderAsync(Guid id) => LeaveListAsync(() => Mail.ShowAsync(Settings.ViewOf(id), id));

    /// <summary>The own inbox counts as the open folder, so new mail leaves from there.</summary>
    private Task SelectAllInboxesAsync() => LeaveListAsync(() => Mail.ShowAsync(new(IsAllInboxes: true), Mail.Folders.FirstOrDefault(folder => folder.Role == "inbox")?.Id));

    private async Task LeaveListAsync(Func<Task> open)
    {
        panel = null;
        reading = false;
        Selection.Clear();
        await Writer.ParkAsync();
        Reading.Close();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        await open();
    }

    private async Task SelectSearchAsync(SavedSearch search)
    {
        // Its folder may be gone. Then everything is searched, which finds at least the same.
        var folder = Mail.Folders.FirstOrDefault(folder => folder.Id == search.FolderId);
        panel = null;
        reading = false;
        searchNumber++;
        Selection.Clear();
        await Writer.ParkAsync();
        Reading.Close();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        await Mail.ShowAsync(new(search.Search, IsEverywhere: folder is null, WithSubfolders: folder is not null && search.WithSubfolders), folder?.Id);
        Mail.ExtendSearch();
    }

    /// <summary>What was searched for is a name already, for a start.</summary>
    private string SearchName => Mail.View.ToSearch(Text.IsGerman) is { Length: > SavedSearch.MaxNameLength } text ? text[..SavedSearch.MaxNameLength] : Mail.View.ToSearch(Text.IsGerman);

    private async Task SaveSearchAsync(string name)
    {
        var search = new SavedSearch(Guid.CreateVersion7(), name, Mail.View.ToSearch(Text.IsGerman), Mail.View.IsEverywhere ? null : Mail.Folder?.Id, Mail.View is { IsEverywhere: false, WithSubfolders: true });
        Close();
        await Settings.SetSavedSearchesAsync([.. Settings.SavedSearches, search]);
        await SelectSearchAsync(search);
    }

    /// <summary>First what cowlook knows, at once. When somebody stops typing, the mail server looks into the messages.</summary>
    private async Task SearchAsync(string text)
    {
        var number = ++searchNumber;
        await Task.Delay(TypingPause);
        if (number != searchNumber)
        {
            return;
        }

        reading = false;
        Selection.Clear();
        await Mail.ShowAsync(Mail.View with { Search = text, IsInBody = false });
        await Task.Delay(ThinkingPause);
        if (number == searchNumber && text.Trim().Length > 1)
        {
            Mail.ExtendSearch();
        }
    }

    /// <summary>The shortcuts of Outlook on the web. Text fields keep their keys to themselves.</summary>
    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (args is { CtrlKey: true, ShiftKey: true, AltKey: false, MetaKey: false, Code: ['D', 'i', 'g', 'i', 't', >= '1' and <= '9' and var digit] })
        {
            if (Settings.QuickSteps.ElementAtOrDefault(digit - '1') is { } step)
            {
                await RunAsync(null, step);
            }

            return;
        }

        if (args.CtrlKey || args.MetaKey || args.AltKey)
        {
            return;
        }

        switch (args.Key)
        {
            case "/":
                await (searchBox?.FocusAsync() ?? ValueTask.CompletedTask);
                break;
            case "Escape" when reading && IsFullView:
                Back();
                break;
            case "Escape" when Selection.Count == 0 && Reading.RowId is not null && !IsFullView:
                await CloseMessageAsync();
                break;
            case "Escape":
                Selection.Clear();
                break;
            case "Delete":
                await ActAsync(new("delete", IsPermanent: args.ShiftKey));
                break;
            case "e":
                await ActAsync(new("archive"));
                break;
            case "q":
                await ActAsync(new("setRead", true));
                break;
            case "u":
                await ActAsync(new("setRead", false));
                break;
            case "j":
                await ActAsync(new(Mail.Folder?.Role == "junk" ? "markNotJunk" : "markJunk"));
                break;
            case "Insert":
                await ActAsync(new("setFlagged", true));
                break;
            case "n":
                await WriteAsync(new("new"));
                break;
            case "r" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new(Settings.RepliesToAll ? "replyAll" : "reply", latest.Id));
                break;
            case "R" or "a" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new("replyAll", latest.Id));
                break;
            case "f" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new("forward", latest.Id));
                break;
            case "ArrowDown" when Writer.Active is null && Reading.RowId is null && !IsFullView && Mail.LoadedRows is [var first, ..]:
                await OpenAsync(first);
                break;
            case "ArrowDown" or "ArrowUp" when Writer.Active is null && Reading.RowId is { } open && Mail.FindNeighbour(open, args.Key == "ArrowDown" ? 1 : -1) is { } neighbour:
                await OpenAsync(neighbour);
                break;
        }
    }
}
