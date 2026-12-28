using Cowlook.Client.Components.Common;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

public sealed partial class FolderPane : IDisposable
{
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Select { get; set; }

    /// <summary>Messages were dropped on this folder.</summary>
    [Parameter] public EventCallback<Guid> Dropped { get; set; }
    [Parameter] public EventCallback OutboxOpened { get; set; }

    private Question? asking;
    private Guid? dropTarget;

    private sealed record Question(string Title, string? Message, string Confirm, bool HasInput, string Value, Func<string, Task> Answer);

    /// <summary>The tree as lines, without what is below a closed folder.</summary>
    private IEnumerable<(FolderSummary Folder, int Depth, bool HasChildren)> Visible
    {
        get
        {
            var children = Mail.Folders.ToLookup(folder => folder.ParentId);
            var known = Mail.Folders.Select(folder => folder.Id).ToHashSet();
            return Below(Mail.Folders.Where(folder => folder.ParentId is not { } parent || !known.Contains(parent)), 0);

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
        var isOwn = folder.Role is null;
        var isBin = folder.Role is "trash" or "junk";
        return
        [
            new("folder.markRead", Text["MarkAllRead"], () => Mail.MarkFolderReadAsync(folder.Id), "mail", IsDisabled: folder.Unread == 0),
            new("folder.favourite", Text[Settings.FavouriteFolders.Contains(folder.Id) ? "RemoveFavourite" : "AddFavourite"], () => ToggleFavouriteAsync(folder.Id), "star", IsDisabled: !folder.IsSelectable),
            new("folder.new", Text["NewSubfolder"], () => AskName(folder), "folder"),
            new("folder.rename", Text["Rename"], () => Ask(new(Text["Rename"], null, Text["Save"], true, folder.Name, name => Mail.ChangeFolderAsync(folder.Id, new(Name: name)))),
                "compose", IsDisabled: !isOwn, StartsGroup: true),
            new("folder.toTop", Text["MoveToTop"], () => Mail.ChangeFolderAsync(folder.Id, new(ToTopLevel: true)), "move", IsDisabled: !isOwn || folder.ParentId is null),
            new("folder.empty", Text["EmptyFolder"], () => Ask(new(Text["EmptyFolder"], string.Format(Text.Culture, Text[isBin ? "EmptyFolderForGood" : "EmptyFolderToTrash"], Text.FolderName(folder)),
                Text["EmptyFolder"], false, "", _ => Mail.EmptyFolderAsync(folder.Id))), "trash", IsDisabled: folder.Total == 0, StartsGroup: true),
            new("folder.delete", Text["DeleteFolder"], () => AskDeleteAsync(folder), "trash", IsDisabled: !isOwn)
        ];
    }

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
        return folder.IsSelectable ? Dropped.InvokeAsync(folder.Id) : Task.CompletedTask;
    }
}
