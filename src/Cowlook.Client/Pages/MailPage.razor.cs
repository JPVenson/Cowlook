using Cowlook.Client.Components.Mail;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Pages;

public sealed partial class MailPage : IDisposable
{
    [Inject] private ISessionService Session { get; set; } = default!;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IReadingService Reading { get; set; } = default!;
    [Inject] private ISelectionService Selection { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private ILiveService Live { get; set; } = default!;
    [Inject] private IComposeService Writer { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;

    private MailText Text { get; set; } = new("auto", fallback: "en");

    private string? panel;
    private bool foldersVisible = true;
    private bool reading;
    private string? readingPosition;
    private Guid? dragged;
    private MessageList? list;
    private ReadingPane? pane;
    private ElementReference searchBox, drawerButton, drawerClose, settingsButton, composeButton;
    private Func<ValueTask>? focusAfterRender;

    private bool HasWriteError => Mail.HasWriteError || Settings.HasWriteError || Session.HasSignOutError;

    private bool IsFullView => Settings.ReadingPosition == "hidden";

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Settings.Changed -= Refresh;
        Live.ConnectionChanged -= Refresh;
    }

    protected override Task OnInitializedAsync()
    {
        Mail.Changed += Refresh;
        Settings.Changed += Refresh;
        Live.ConnectionChanged += Refresh;
        return LoadAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusAfterRender is { } focus)
        {
            focusAfterRender = null;
            await focus();
        }
    }

    private async Task LoadAsync()
    {
        await Session.LoadAsync();
        FollowSettings();
        if (Session.IsReady)
        {
            // For as long as the tab is open. It ends together with the session.
            _ = Live.RunAsync();
            await Outbox.LoadAsync();
        }
    }

    private void Refresh() => _ = InvokeAsync(() =>
    {
        FollowSettings();
        StateHasChanged();
    });

    private void FollowSettings()
    {
        Text = new(Settings.Language, Session.Ui.Cultures?[0] ?? "en");
        if (readingPosition != Settings.ReadingPosition)
        {
            // A message opened in the old place would otherwise cover the list in the new one.
            readingPosition = Settings.ReadingPosition;
            reading = false;
        }
    }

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
        if (row.Thread is { } thread ? thread.UnreadCount > 0 : row.Message.IsUnread)
        {
            await Mail.ApplyAsync([row.RowId], new("setRead", true), isByItself: true);
        }
    }

    private void Back()
    {
        reading = false;
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    /// <summary>Applies a command to the ticked rows or to the open one. When the open one leaves the list, its neighbour opens.</summary>
    private async Task ActAsync(MessageAction action)
    {
        Guid[] ids = Selection.RowIds.Count > 0 ? [.. Selection.RowIds] : Reading.RowId is { } open ? [open] : [];
        var leaves = action.Type is not ("setRead" or "setFlagged" or "setPinned" or "copy") && Reading.RowId is { } current && ids.Contains(current);
        var next = leaves && ids.Length == 1 ? Mail.FindNeighbour(ids[0], 1) ?? Mail.FindNeighbour(ids[0], -1) : null;
        Selection.Clear();
        await Mail.ApplyAsync(ids, action);
        if (!leaves)
        {
            await Reading.RefreshAsync();
        }
        else if (next is not null && !IsFullView)
        {
            await Reading.OpenAsync(next);
        }
        else
        {
            Reading.Close();
            Back();
        }
    }

    private Task DropAsync(Guid folderId)
    {
        if (dragged is not { } rowId || folderId == Mail.Folder?.Id)
        {
            return Task.CompletedTask;
        }

        dragged = null;
        if (!Selection.RowIds.Contains(rowId))
        {
            Selection.Clear();
            return Mail.ApplyAsync([rowId], new("move", FolderId: folderId));
        }

        return ActAsync(new("move", FolderId: folderId));
    }

    private async Task WriteAsync(DraftSeed seed)
    {
        await Writer.ParkAsync();
        if (seed.Mode is "new" or "open")
        {
            Reading.Close();
        }

        reading = true;
        await Writer.OpenAsync(seed);
    }

    private async Task ContinueAsync(Guid draftId)
    {
        panel = null;
        reading = true;
        await Writer.ParkAsync();
        await Writer.OpenAsync(draftId);
    }

    private async Task ContinueAsync(ComposeSession session)
    {
        if (session == Writer.Active)
        {
            return;
        }

        reading = true;
        await Writer.ParkAsync();
        Writer.Activate(session);
    }

    private void EndWriting()
    {
        // On a narrow screen the form had taken the place of the list.
        reading = Reading.RowId is not null;
        focusAfterRender = () => reading ? pane?.FocusSubjectAsync() ?? ValueTask.CompletedTask : list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
    }

    private void OpenOutbox() => panel = "Outbox";

    private void OpenSettings() => panel = "Settings";

    private void OpenFolders()
    {
        panel = "Folders";
        focusAfterRender = () => drawerClose.FocusAsync();
    }

    private void Close()
    {
        var opener = panel switch { "Folders" => drawerButton, "Settings" => settingsButton, _ => composeButton };
        focusAfterRender = () => opener.FocusAsync();
        panel = null;
    }

    private void CloseOnEscape(KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            Close();
        }
    }

    private async Task SelectFolderAsync(Guid id)
    {
        panel = null;
        reading = false;
        Selection.Clear();
        await Writer.ParkAsync();
        Reading.Close();
        focusAfterRender = () => list?.FocusTitleAsync() ?? ValueTask.CompletedTask;
        await Mail.SelectFolderAsync(id);
    }

    private Task SearchAsync(ChangeEventArgs args)
    {
        reading = false;
        Selection.Clear();
        return Mail.ShowAsync(Mail.View with { Search = args.Value as string ?? "" });
    }

    /// <summary>The shortcuts of Outlook on the web. Text fields keep their keys to themselves.</summary>
    private async Task ShortcutAsync(KeyboardEventArgs args)
    {
        if (args.CtrlKey || args.MetaKey || args.AltKey)
        {
            return;
        }

        switch (args.Key)
        {
            case "/":
                await searchBox.FocusAsync();
                break;
            case "Escape" when reading && IsFullView:
                Back();
                break;
            case "Escape":
                Selection.Clear();
                break;
            case "Delete":
                await ActAsync(new("delete"));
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
            case "Insert":
                await ActAsync(new("setFlagged", true));
                break;
            case "n":
                await WriteAsync(new("new"));
                break;
            case "r" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new("reply", latest.Id));
                break;
            case "R" or "a" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new("replyAll", latest.Id));
                break;
            case "f" when Reading.Messages is [var latest, ..]:
                await WriteAsync(new("forward", latest.Id));
                break;
            case "ArrowDown" or "ArrowUp" when Writer.Active is null && Reading.RowId is { } open && Mail.FindNeighbour(open, args.Key == "ArrowDown" ? 1 : -1) is { } neighbour:
                await OpenAsync(neighbour);
                break;
        }
    }
}
