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
    private FolderSummary? coloured;
    [Inject] private IMailService Mail { get; set; } = default!;
    [Inject] private IOutboxService Outbox { get; set; } = default!;
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IFilterService Filters { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [Inject] private ISearchFolderService SearchFolders { get; set; } = default!;
    [Inject] private IQuotaService Quotas { get; set; } = default!;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [CascadingParameter] private ShellContext Shell { get; set; } = default!;
    [Parameter] public EventCallback<Guid> Select { get; set; }

    [Parameter] public EventCallback<SavedSearch> SearchSelected { get; set; }

    /// <summary>The inboxes of all mailboxes in one list.</summary>
    [Parameter] public EventCallback AllInboxesSelected { get; set; }

    /// <summary>Messages of a file are to go into a folder.</summary>
    [Parameter] public EventCallback<Guid> ImportWanted { get; set; }

    /// <summary>Messages were dropped on this folder.</summary>
    [Parameter] public EventCallback<Guid> Dropped { get; set; }
    [Parameter] public EventCallback OutboxOpened { get; set; }

    private Question? asking;
    private FolderSummary? shared;
    private Guid? dropTarget;
    private Guid? draggedFolder;

    private (IReadOnlyList<FolderSummary>? Of, ILookup<(Guid, Guid?), FolderSummary>? Level) levels;

    /// <summary>The place between two folders under the pointer, as a place in the level of the dragged folder.</summary>
    private int? dropPlace;

    /// <summary>Set with the first move: a page that changes while a drag begins ends it in some browsers.</summary>
    private bool showsGaps;

    private sealed record Question(string Title, string? Message, string Confirm, bool HasInput, string Value, Func<string, Task> Answer);

    /// <summary>The accounts below each other (Q51), each with its lines. Whoever has one account sees no heading for it.</summary>
    private IReadOnlyList<(AccountSummary? Account, IReadOnlyList<(FolderSummary Folder, int Depth, bool HasChildren)> Folders)> Sections => !Accounts.HasSeveral ? [(null, [.. LinesOf(Mail.Folders)])]
        : [.. Accounts.Accounts.Select(account => ((AccountSummary?)account, (IReadOnlyList<(FolderSummary, int, bool)>)(IsClosed(account) ? [] : [.. LinesOf([.. Mail.Folders.Where(folder => folder.AccountId == account.Id)])])))];

    /// <summary>A message to a favourite person.</summary>
    [Parameter] public EventCallback<MailAddress> PersonWritten { get; set; }

    private SavedSearch? OpenSearch => Settings.SavedSearches.FirstOrDefault(search => Mail.View.Shows(search, Mail.Folder?.Id));

    private bool IsOpen(FolderSummary folder) => folder.Id == Mail.Folder?.Id && OpenSearch is null && !Mail.View.IsAllInboxes && !Settings.FavouritePeople.Any(IsOpen);

    private bool IsOpen(FavouritePerson person) => Mail.View.Shows(SearchFor(person), Mail.Folder?.Id);

    private IReadOnlyList<FolderSummary> Inboxes => [.. Mail.Folders.Where(folder => folder is { Role: "inbox", IsShared: false })];

    private bool IsClosed(AccountSummary account) => Settings.CollapsedFolders.Contains(account.Id);

    private int UnreadIn(AccountSummary account) => Mail.Folders.Where(folder => folder.AccountId == account.Id && folder.Role == "inbox").Sum(folder => folder.Unread);

    /// <summary>Two favourites with the same name can only be told apart by their account.</summary>
    private string? AccountOfFavourite(FolderSummary folder) => Accounts.HasSeveral && Favourites.Count(other => Text.FolderName(other) == Text.FolderName(folder)) > 1 ? Accounts.Find(folder.AccountId)?.Address : null;

    /// <summary>The tree as lines, without what is below a closed folder.</summary>
    private IEnumerable<(FolderSummary Folder, int Depth, bool HasChildren)> LinesOf(IReadOnlyList<FolderSummary> all)
    {
        var children = all.ToLookup(folder => folder.ParentId);
        var known = all.Select(folder => folder.Id).ToHashSet();
        return Below(all.Where(folder => folder.ParentId is not { } parent || !known.Contains(parent)).OrderBy(folder => folder.IsShared), 0);

        IEnumerable<(FolderSummary, int, bool)> Below(IEnumerable<FolderSummary> folders, int depth) => folders.SelectMany(folder =>
        {
            var hasChildren = children[folder.Id].Any();
            return hasChildren && !Settings.CollapsedFolders.Contains(folder.Id)
                ? Below(children[folder.Id], depth + 1).Prepend((folder, depth, true))
                : [(folder, depth, hasChildren)];
        });
    }

    /// <summary>While a folder is dragged there is a place to drop it before every folder of its level, and one below the last.</summary>
    private IEnumerable<(FolderSummary Folder, int Depth, bool HasChildren, int? GapBefore, (int Place, int Depth)? GapAfter)> WithGaps(IReadOnlyList<(FolderSummary Folder, int Depth, bool HasChildren)> lines)
    {
        var level = showsGaps && Mail.Folders.FirstOrDefault(folder => folder.Id == draggedFolder) is { } dragged ? FolderOrder.LevelOf(Mail.Folders, dragged) : [];
        var places = level.Index().ToDictionary(entry => entry.Item.Id, entry => entry.Index);

        // What is open below the last folder of the level still belongs to it.
        var last = lines.Index().LastOrDefault(line => places.ContainsKey(line.Item.Folder.Id), (Index: -1, Item: default));
        var end = last.Index;
        while (end >= 0 && end + 1 < lines.Count && lines[end + 1].Depth > last.Item.Depth)
        {
            end++;
        }

        return lines.Index().Select(line => (line.Item.Folder, line.Item.Depth, line.Item.HasChildren,
            places.TryGetValue(line.Item.Folder.Id, out var place) ? place : (int?)null, line.Index == end ? (places.Count, last.Item.Depth) : ((int, int)?)null));
    }

    public void Dispose()
    {
        Mail.Changed -= Refresh;
        Outbox.Changed -= Refresh;
        Settings.Changed -= Refresh;
        Accounts.Changed -= Refresh;
        SearchFolders.Changed -= Refresh;
        Quotas.Changed -= Refresh;
    }

    protected override void OnInitialized()
    {
        Mail.Changed += Refresh;
        Outbox.Changed += Refresh;
        Settings.Changed += Refresh;
        Accounts.Changed += Refresh;
        SearchFolders.Changed += Refresh;
        Quotas.Changed += Refresh;
        _ = SearchFolders.RefreshAsync();
    }

    private string? ColourOf(FolderSummary folder) => Settings.FolderColours.FirstOrDefault(entry => entry.FolderId == folder.Id)?.Colour;

    private Task ChooseColour(FolderSummary folder)
    {
        coloured = folder;
        StateHasChanged();
        return Task.CompletedTask;
    }

    private Task PaintAsync(Guid folderId, string? colour)
    {
        coloured = null;
        return Settings.SetFolderColourAsync(folderId, colour);
    }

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

    /// <summary>Everything somebody has sent, wherever it is.</summary>
    private static SavedSearch SearchFor(FavouritePerson person) => new(Guid.Empty, person.Name ?? person.Address, $"from:{person.Address}");

    private IReadOnlyList<MenuItem> ItemsOf(FavouritePerson person) =>
    [
        new("mail.person.write", Text["Person.Write"], () => PersonWritten.InvokeAsync(new(person.Name, person.Address)), "mail"),
        new("mail.person.remove", Text["RemoveFavourite"], () => Settings.ToggleFavouriteAsync(person), "star"),
        new("mail.person.up", Text["MoveUp"], () => MovePersonAsync(person, -1), IsDisabled: person == Settings.FavouritePeople[0], StartsGroup: true),
        new("mail.person.down", Text["MoveDown"], () => MovePersonAsync(person, 1), IsDisabled: person == Settings.FavouritePeople[^1])
    ];

    private Task MovePersonAsync(FavouritePerson person, int offset)
    {
        var people = Settings.FavouritePeople.ToList();
        var index = people.IndexOf(person);
        people.RemoveAt(index);
        people.Insert(index + offset, person);
        return Settings.SetFavouritePeopleAsync(people);
    }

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

    private IReadOnlyList<MenuItem> ItemsOf(SavedSearch search) =>
    [
        new("savedSearch.rename", Text["Rename"], () => Ask(new(Text["Rename"], null, Text["Save"], true, search.Name, name => ReplaceAsync(search, search with { Name = name }))), "compose"),
        new("savedSearch.replace", Text["SavedSearch.replace"], () => ReplaceAsync(search, search with { Search = Mail.View.ToSearch(Text.IsGerman), FolderId = Mail.View.IsEverywhere ? null : Mail.Folder?.Id, WithSubfolders = Mail.View is { IsEverywhere: false, WithSubfolders: true } }),
            "search", IsDisabled: !Mail.View.IsSearch || search == OpenSearch),
        new("savedSearch.up", Text["MoveUp"], () => MoveSearchAsync(search, -1), IsDisabled: search == Settings.SavedSearches[0], StartsGroup: true),
        new("savedSearch.down", Text["MoveDown"], () => MoveSearchAsync(search, 1), IsDisabled: search == Settings.SavedSearches[^1]),
        new("savedSearch.delete", Text["SavedSearch.delete"], () => Settings.SetSavedSearchesAsync([.. Settings.SavedSearches.Where(other => other.Id != search.Id)]), "trash", StartsGroup: true)
    ];

    private Task ReplaceAsync(SavedSearch search, SavedSearch changed) => Settings.SetSavedSearchesAsync([.. Settings.SavedSearches.Select(other => other.Id == search.Id ? changed : other)]);

    private Task MoveSearchAsync(SavedSearch search, int offset)
    {
        var searches = Settings.SavedSearches.ToList();
        var index = searches.FindIndex(other => other.Id == search.Id);
        searches.RemoveAt(index);
        searches.Insert(Math.Clamp(index + offset, 0, searches.Count), search);
        return Settings.SetSavedSearchesAsync(searches);
    }

    private IReadOnlyList<MenuItem> ItemsOf(FolderSummary folder)
    {
        var isOwn = FolderOrder.CanPlace(folder);
        var level = LevelOf(folder);
        var place = level.Index().FirstOrDefault(entry => entry.Item.Id == folder.Id).Index;
        var isBin = folder.Role is "trash" or "junk";
        return
        [
            new("folder.markRead", Text["MarkAllRead"], () => Mail.MarkFolderReadAsync(folder.Id), "mail", IsDisabled: folder.Unread == 0),
            new("folder.favourite", Text[Settings.FavouriteFolders.Contains(folder.Id) ? "RemoveFavourite" : "AddFavourite"], () => ToggleFavouriteAsync(folder.Id), "star", IsDisabled: !folder.IsSelectable),
            new("folder.new", Text["NewSubfolder"], () => AskName(folder), "folder", IsDisabled: folder.IsShared),
            new("folder.rename", Text["Rename"], () => Rename(folder),
                "compose", IsDisabled: !isOwn, StartsGroup: true),
            new("folder.move", $"{Text["MoveTo"]}…", () => AskPlaceAsync(folder), "move", IsDisabled: !isOwn),
            new("folder.orderUp", Text["MoveUp"], () => PlaceAsync(folder, place - 1), IsDisabled: place == 0, StartsGroup: true),
            new("folder.orderDown", Text["MoveDown"], () => PlaceAsync(folder, place + 1), IsDisabled: place >= level.Count - 1),
            new("folder.orderByName", Text["FoldersByName"], () => Mail.SortFoldersByNameAsync(folder.Id), IsDisabled: !level.Any(other => other.IsPlaced)),
            new("folder.colour", $"{Text["FolderColour.menu"]}…", () => ChooseColour(folder)),
            new("folder.share", Text["Share.menu"], () => Share(folder), "people", IsDisabled: folder.IsShared || !folder.IsSelectable || folder.Role == "snoozed" || Accounts.Find(folder.AccountId) is { IsPrimary: false }, StartsGroup: true),
            new("folder.import", $"{Text["Import.mail"]}…", () => ImportWanted.InvokeAsync(folder.Id), "upload", IsDisabled: !folder.IsSelectable || !folder.CanInsert || folder.Role is "drafts" or "snoozed", StartsGroup: true),
            MenuItem.ForFile("folder.export", Text["ExportFolder"], Mail.GetExportAddress(folder.Id)) with { IsDisabled = folder.Total == 0 || !folder.IsSelectable },
            new("folder.empty", Text["EmptyFolder"], () => Ask(new(Text["EmptyFolder"], string.Format(Text.Culture, Text[isBin ? "EmptyFolderForGood" : "EmptyFolderToTrash"], Text.FolderName(folder)),
                Text["EmptyFolder"], false, "", _ => Mail.EmptyFolderAsync(folder.Id))), "trash", IsDisabled: folder.Total == 0 || folder.IsShared, StartsGroup: true),
            new("folder.delete", Text["DeleteFolder"], () => AskDeleteAsync(folder), "trash", IsDisabled: !isOwn)
        ];
    }

    /// <summary>Every row asks for its level, so the levels are sorted out once for each list of folders.</summary>
    private IReadOnlyList<FolderSummary> LevelOf(FolderSummary folder)
    {
        if (!ReferenceEquals(levels.Of, Mail.Folders))
        {
            levels = (Mail.Folders, Mail.Folders.Where(FolderOrder.CanPlace).ToLookup(other => (other.AccountId, other.ParentId)));
        }

        return FolderOrder.CanPlace(folder) ? [.. levels.Level![(folder.AccountId, folder.ParentId)]] : [];
    }

    private Task PlaceAsync(FolderSummary folder, int place)
    {
        Shell.Report(Text.Format("Todo.Moved", folder.Name, place + 1, FolderOrder.LevelOf(Mail.Folders, folder).Count));
        return Mail.PlaceFolderAsync(folder.Id, place);
    }

    private Task Rename(FolderSummary folder) => Ask(new(Text["Rename"], null, Text["Save"], true, folder.Name, name => Mail.ChangeFolderAsync(folder.Id, new(Name: name))));

    private Task RenameByKey(FolderSummary folder, KeyboardEventArgs args) =>
        args is { Key: "F2", CtrlKey: false, AltKey: false, MetaKey: false, ShiftKey: false } && FolderOrder.CanPlace(folder) ? Rename(folder) : Task.CompletedTask;

    private async Task AskPlaceAsync(FolderSummary folder)
    {
        if (await Shell.ChooseFolderAsync(new(string.Format(Text.Culture, Text["MoveFolder"], folder.Name), Text["Move"], [folder.Id], AllowsTopLevel: folder.ParentId is not null, folder.AccountId)) is { } place)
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

    private Task AskName(FolderSummary? parent, Guid? accountId = null) =>
        Ask(new(parent is not null ? string.Format(Text.Culture, Text["NewFolderIn"], Text.FolderName(parent)) : Accounts.Find(accountId) is { } account ? Text.Format("Accounts.newFolder", account.Address) : Text["NewFolder"],
            null, Text["Create"], true, "", name => Mail.CreateFolderAsync(parent?.Id, name, accountId)));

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

    private void Enter(FolderSummary folder) => (dropTarget, dropPlace, showsGaps) = (folder.IsSelectable && CanDrop(folder) ? folder.Id : null, null, draggedFolder is not null);

    /// <summary>Messages go into every mailbox, folders stay in theirs.</summary>
    private bool CanDrop(FolderSummary folder) => draggedFolder is not { } id || Mail.Folders.FirstOrDefault(other => other.Id == id)?.AccountId == folder.AccountId;

    private void EndDrag() => (draggedFolder, dropTarget, dropPlace, showsGaps) = (null, null, null, false);

    private Task DropBetweenAsync(int place)
    {
        var moved = Mail.Folders.FirstOrDefault(folder => folder.Id == draggedFolder);
        EndDrag();
        if (moved is null)
        {
            return Task.CompletedTask;
        }

        // The folder leaves its old place first, so everything behind it moves up by one.
        var before = FolderOrder.LevelOf(Mail.Folders, moved).Index().First(entry => entry.Item.Id == moved.Id).Index;
        var target = place > before ? place - 1 : place;
        return target == before ? Task.CompletedTask : PlaceAsync(moved, target);
    }

    private Task DropAsync(FolderSummary folder)
    {
        var dragged = draggedFolder;
        EndDrag();
        if (dragged is { } moved)
        {
            return moved == folder.Id || folder.IsShared || IsBelow(folder, moved) || Mail.Folders.FirstOrDefault(other => other.Id == moved)?.AccountId != folder.AccountId ? Task.CompletedTask : MoveAsync(moved, folder.Id);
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
