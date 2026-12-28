using Cowlook.Client.Components.Common;
using Cowlook.Client.Components.Shell;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

public sealed partial class FolderPane : IDisposable
{
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Select { get; set; }

    /// <summary>Messages were dropped on this folder.</summary>
    [Parameter] public EventCallback<Guid> Dropped { get; set; }
    [Parameter] public EventCallback OutboxOpened { get; set; }

    private Question? asking;
    private FolderSummary? shared;
    private Guid? dropTarget;
    private Guid? draggedFolder;

    private sealed record Question(string Title, string? Message, string Confirm, bool HasInput, string Value, Func<string, Task> Answer);

    /// <summary>The tree as lines, without what is below a closed folder.</summary>
    private IEnumerable<(FolderSummary Folder, int Depth, bool HasChildren)> Visible
    {
        get
        {
            var children = Mail.Folders.ToLookup(folder => folder.ParentId);
            var known = Mail.Folders.Select(folder => folder.Id).ToHashSet();
            return Below(Mail.Folders.Where(folder => folder.ParentId is not { } parent || !known.Contains(parent)).OrderBy(folder => folder.IsShared), 0);

            IEnumerable<(FolderSummary, int, bool)> Below(IEnumerable<FolderSummary> folders, int depth) => folders.SelectMany(folder =>
            {
                var hasChildren = children[folder.Id].Any();
                return hasChildren && !Settings.CollapsedFolders.Contains(folder.Id)
                    ? Below(children[folder.Id], depth + 1).Prepend((folder, depth, true))
                    : [(folder, depth, hasChildren)];
            });
        }
    }

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Outbox.Changed -= Refresh;
        Settings.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Outbox.Changed += Refresh;
        Settings.Changed += Refresh;
    }

    private Guid? FirstShared => Visible.Select(line => line.Folder).FirstOrDefault(folder => folder.IsShared)?.Id;

    private static string IconOf(FolderSummary folder) => folder.Role == "snoozed" ? "clock" : folder.Role ?? (folder is { IsShared: true, Name: "INBOX" } ? "inbox" : folder is { IsShared: true, ParentId: null } ? "person" : "folder");

    private static int CountOf(FolderSummary folder) => folder.Role switch
    {
        "drafts" => folder.Total,
        "sent" or "trash" => 0,
        _ => folder.Unread
    };

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private Task ToggleAsync(Guid id) => Settings.SetCollapsedFoldersAsync(
        Settings.CollapsedFolders.Contains(id) ? [.. Settings.CollapsedFolders.Where(other => other != id)] : [.. Settings.CollapsedFolders, id]);

    private IReadOnlyList<FolderSummary> Favourites =>
        [.. Settings.FavouriteFolders.Select(id => Mail.Folders.FirstOrDefault(folder => folder.Id == id)).OfType<FolderSummary>()];

    private Task ToggleFavouriteAsync(Guid id) => Settings.SetFavouriteFoldersAsync(
        Settings.FavouriteFolders.Contains(id) ? [.. Settings.FavouriteFolders.Where(other => other != id)] : [.. Settings.FavouriteFolders, id]);

    private Task MoveFavouriteAsync(Guid id, int offset)
    {
        var ids = Settings.FavouriteFolders.ToList();
        var index = ids.IndexOf(id);
        ids.RemoveAt(index);
        ids.Insert(index + offset, id);
        return Settings.SetFavouriteFoldersAsync(ids);
    }

    private IReadOnlyList<MenuItem> FavouriteItemsOf(FolderSummary folder) =>
    [
        new("folder.markRead", Text["MarkAllRead"], () => Mail.MarkFolderReadAsync(folder.Id), "mail", IsDisabled: folder.Unread == 0),
        new("folder.favourite", Text["RemoveFavourite"], () => ToggleFavouriteAsync(folder.Id), "star"),
        new("folder.favourite.up", Text["MoveUp"], () => MoveFavouriteAsync(folder.Id, -1), IsDisabled: folder.Id == Favourites[0].Id, StartsGroup: true),
        new("folder.favourite.down", Text["MoveDown"], () => MoveFavouriteAsync(folder.Id, 1), IsDisabled: folder.Id == Favourites[^1].Id)
    ];

    private IReadOnlyList<MenuItem> ItemsOf(FolderSummary folder)
    {
        var isOwn = IsOwn(folder);
        var isBin = folder.Role is "trash" or "junk";
        return
        [
            new("folder.markRead", Text["MarkAllRead"], () => Mail.MarkFolderReadAsync(folder.Id), "mail", IsDisabled: folder.Unread == 0),
            new("folder.favourite", Text[Settings.FavouriteFolders.Contains(folder.Id) ? "RemoveFavourite" : "AddFavourite"], () => ToggleFavouriteAsync(folder.Id), "star", IsDisabled: !folder.IsSelectable),
            new("folder.new", Text["NewSubfolder"], () => AskName(folder), "folder", IsDisabled: folder.IsShared),
            new("folder.rename", Text["Rename"], () => Rename(folder),
                "compose", IsDisabled: !isOwn, StartsGroup: true),
            new("folder.move", $"{Text["MoveTo"]}…", () => AskPlaceAsync(folder), "move", IsDisabled: !isOwn),
            new("folder.share", Text["Share.menu"], () => Share(folder), "people", IsDisabled: folder.IsShared || !folder.IsSelectable || folder.Role == "snoozed", StartsGroup: true),
            new("folder.empty", Text["EmptyFolder"], () => Ask(new(Text["EmptyFolder"], string.Format(Text.Culture, Text[isBin ? "EmptyFolderForGood" : "EmptyFolderToTrash"], Text.FolderName(folder)),
                Text["EmptyFolder"], false, "", _ => Mail.EmptyFolderAsync(folder.Id))), "trash", IsDisabled: folder.Total == 0 || folder.IsShared, StartsGroup: true),
            new("folder.delete", Text["DeleteFolder"], () => AskDeleteAsync(folder), "trash", IsDisabled: !isOwn)
        ];
    }

    /// <summary>Folders with a role belong to the mailbox, shared ones to somebody else.</summary>
    private static bool IsOwn(FolderSummary folder) => folder is { Role: null, IsShared: false };

    private Task Rename(FolderSummary folder) => Ask(new(Text["Rename"], null, Text["Save"], true, folder.Name, name => Mail.ChangeFolderAsync(folder.Id, new(Name: name))));

    private Task RenameByKey(FolderSummary folder, KeyboardEventArgs args) =>
        args is { Key: "F2", CtrlKey: false, AltKey: false, MetaKey: false, ShiftKey: false } && IsOwn(folder) ? Rename(folder) : Task.CompletedTask;

    private async Task AskPlaceAsync(FolderSummary folder)
    {
        if (await Shell.ChooseFolderAsync(new(string.Format(Text.Culture, Text["MoveFolder"], folder.Name), Text["Move"], [folder.Id], AllowsTopLevel: folder.ParentId is not null)) is { } place)
        {
            await MoveAsync(folder.Id, place.FolderId);
        }
    }

    private Task MoveAsync(Guid id, Guid? parentId) => Mail.ChangeFolderAsync(id, parentId is null ? new(ToTopLevel: true) : new(ParentId: parentId));

    private async Task AskDeleteAsync(FolderSummary folder)
    {
        var question = new Question(Text["DeleteFolder"], string.Format(Text.Culture, Text["DeleteFolderQuestion"], folder.Name), Text["Delete"], false, "",
            _ => Mail.DeleteFolderAsync(folder.Id));
        await Ask(question);
        StateHasChanged();

        // The mail server may have to be asked, and nobody should wait for that.
        if (await Filters.FindRulesUsingAsync(folder.Id) is { Count: > 0 } rules && asking == question)
        {
            asking = question with { Message = $"{question.Message} {Text.Format("DeleteFolderRules", string.Join(", ", rules))}" };
        }
    }

    private Task AskName(FolderSummary? parent) =>
        Ask(new(parent is null ? Text["NewFolder"] : string.Format(Text.Culture, Text["NewFolderIn"], Text.FolderName(parent)), null, Text["Create"], true, "",
            name => Mail.CreateFolderAsync(parent?.Id, name)));

    private Task Share(FolderSummary? folder)
    {
        shared = folder;

        // Called from an entry of a menu, which renders only itself.
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task Ask(Question question)
    {
        asking = question;
        return Task.CompletedTask;
    }

    private Task AnswerAsync(string value)
    {
        var question = asking!;
        asking = null;
        return question.Answer(value);
    }

    private void Enter(FolderSummary folder) => dropTarget = folder.IsSelectable ? folder.Id : null;

    private Task DropAsync(FolderSummary folder)
    {
        dropTarget = null;
        if (draggedFolder is { } moved)
        {
            draggedFolder = null;
            return moved == folder.Id || folder.IsShared || IsBelow(folder, moved) ? Task.CompletedTask : MoveAsync(moved, folder.Id);
        }

        return folder.IsSelectable ? Dropped.InvokeAsync(folder.Id) : Task.CompletedTask;
    }

    private bool IsBelow(FolderSummary folder, Guid other)
    {
        for (var parent = folder.ParentId; parent is not null; parent = Mail.Folders.FirstOrDefault(candidate => candidate.Id == parent)?.ParentId)
        {
            if (parent == other)
            {
                return true;
            }
        }

        return false;
    }
}
