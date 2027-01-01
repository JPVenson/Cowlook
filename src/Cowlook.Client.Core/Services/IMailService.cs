using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Folders, the list of the open folder, and everything that can be done with its messages.</summary>
public interface IMailService
{
    /// <summary>Raised when something on the screen may look different.</summary>
    event Action? Changed;

    /// <summary>Raised when the list has to be read again from its first visible row.</summary>
    event Action? ListChanged;

    IReadOnlyList<FolderSummary> Folders { get; }
    FolderSummary? Folder { get; }

    /// <summary>Where a search through all folders looks: everywhere but in Junk and Trash.</summary>
    IReadOnlyList<Guid> SearchedFolders { get; }
    ListView View { get; }

    /// <summary>One row for each conversation. A search through all folders shows single messages.</summary>
    bool HasConversations { get; }

    /// <summary>Whether the rows come from many folders.</summary>
    bool IsAcrossFolders { get; }

    /// <summary>Whether the mail server is still looking into the messages.</summary>
    bool IsSearchingBodies { get; }

    /// <summary>The mail server could not look into the messages, or took too long. What is shown is what is known without it.</summary>
    bool HasBodySearchFailed { get; }

    /// <summary>Rows of the whole list, or null until the first answer.</summary>
    int? Total { get; }

    /// <summary>False while the server still fetches older mail.</summary>
    bool IsComplete { get; }
    bool IsApplyingAction { get; }

    /// <summary>How far an action on a whole list is, or null.</summary>
    (int Done, int Total)? Progress { get; }
    bool HasReadError { get; }
    bool HasWriteError { get; }

    /// <summary>The colleague who shares the folder has not allowed what was tried last.</summary>
    bool IsRefused { get; }
    bool CanUndo { get; }

    Task OpenAsync(IReadOnlyList<FolderSummary> folders);

    Task SelectFolderAsync(Guid folderId);

    /// <param name="folderId">Another folder than the one that is open.</param>
    Task ShowAsync(ListView view, Guid? folderId = null);

    /// <summary>Lets the mail server look into the whole messages, after what is known here has been shown.</summary>
    void ExtendSearch();

    /// <summary>Does not wait for the mail server any longer.</summary>
    void StopSearch();

    Task SetConversationsAsync(bool isOn);

    /// <summary>Reads lines of the list, headings included.</summary>
    /// <returns>The lines and how many there are in all.</returns>
    Task<(IReadOnlyList<ListEntry> Entries, int Total)> ReadAsync(int start, int count, CancellationToken cancellationToken);

    /// <summary>How many lines of this list have come since a moment. Zero if nobody can say it.</summary>
    /// <param name="known">What had come in that very second, because mail servers count in seconds.</param>
    Task<int> CountSinceAsync(DateTimeOffset time, IReadOnlySet<Guid> known);

    /// <summary>Single messages by their ids, wherever they are.</summary>
    Task<IReadOnlyList<MessageSummary>> FindMessagesAsync(IReadOnlyList<Guid> ids);

    /// <summary>
    /// A row of the list on the screen that has been read, or null. While the list is read again, and for places nobody has scrolled to since, it is the row as it was
    /// before. So what somebody has ticked does not lose its commands because new mail arrives.
    /// </summary>
    MessageRow? FindRow(Guid rowId);

    /// <summary>The row before or after another one, as far as it has been read.</summary>
    MessageRow? FindNeighbour(Guid rowId, int offset);

    IReadOnlyList<MessageRow> LoadedRows { get; }

    /// <param name="key">See <see cref="MessageGroup.Key"/>.</param>
    bool IsGroupOpen(string key);

    /// <summary>Hides the rows below a heading, or shows them again. It holds until the person leaves.</summary>
    void ToggleGroup(string key);

    bool IsConversationOpen(Guid rowId);

    /// <summary>Shows every message of a conversation below its row, those of other folders included, or hides them again.</summary>
    Task ToggleConversationAsync(Guid rowId);

    /// <param name="isByItself">Nobody asked for it, so there is nothing to undo.</param>
    Task ApplyAsync(IReadOnlyCollection<Guid> rowIds, MessageAction action, bool isByItself = false);

    /// <summary>Applies an action to everything the list has, whether it was read or not. It cannot be undone.</summary>
    /// <param name="except">Rows that are left out.</param>
    /// <param name="until">Mail that came later is not meant.</param>
    /// <summary>Applies several actions to the same rows, one after the other. "Undo" takes all of them back.</summary>
    Task ApplyAllAsync(IReadOnlyCollection<Guid> rowIds, IReadOnlyList<MessageAction> actions);

    Task ApplyToListAsync(MessageAction action, IReadOnlyCollection<Guid> except, DateTimeOffset until);

    /// <summary>Applies an action to single messages of an open conversation.</summary>
    /// <param name="isByItself">Nobody asked for it, so there is nothing to undo.</param>
    Task ApplyToMessagesAsync(IReadOnlyCollection<MessageSummary> messages, MessageAction action, bool isByItself = false);

    Task UndoAsync();

    /// <summary>Cleans up what one sender has sent into the open folder.</summary>
    /// <param name="address">Of the sender.</param>
    /// <param name="keepsLatest">Keep the newest message.</param>
    /// <param name="olderThan">Take only what is older, or null for everything.</param>
    /// <param name="folderId">Another folder than the open one.</param>
    /// <returns>How many messages it was.</returns>
    Task<int> SweepAsync(string address, MessageAction action, bool keepsLatest, DateTimeOffset? olderThan, Guid? folderId = null);

    /// <summary>Moves everything of one sender to the trash, from every folder of the mailbox but sent messages and drafts.</summary>
    /// <returns>How many messages it was.</returns>
    Task<int> DeleteAllFromAsync(string address, Guid accountId);

    Task RefreshFoldersAsync();

    /// <summary>Reads again what could not be read, because the server answers again.</summary>
    Task RecoverAsync();

    /// <summary>Lets the server ask the mail server for news now. What it finds comes over the stream.</summary>
    Task SynchroniseAsync();

    /// <param name="folderIds">Folders whose messages have changed, or null for any.</param>
    void NoteMessagesChanged(IReadOnlyList<Guid>? folderIds);

    /// <returns>Its id, or null if it was not made.</returns>
    /// <param name="accountId">Of a folder at the top. Null for the account of the folder on the screen.</param>
    Task<Guid?> CreateFolderAsync(Guid? parentId, string name, Guid? accountId = null);

    Task ChangeFolderAsync(Guid folderId, FolderChangeRequest change);

    /// <summary>Gives a folder another place among the folders of the same parent.</summary>
    /// <param name="index">See <see cref="FolderOrder.Place"/>.</param>
    Task PlaceFolderAsync(Guid folderId, int index);

    /// <summary>Orders the folders of a level by name again.</summary>
    /// <param name="folderId">Any folder of that level.</param>
    Task SortFoldersByNameAsync(Guid folderId);

    Task DeleteFolderAsync(Guid folderId);

    /// <summary>Puts the messages of files into a folder.</summary>
    Task<ImportOutcome> ImportAsync(Guid folderId, IReadOnlyList<LocalFile> files, Action<ImportProgress> progressed);

    /// <inheritdoc cref="Repositories.IMailRepository.GetExportAddress"/>
    string GetExportAddress(Guid folderId);

    /// <summary>Asks before the browser gets the file, because a download that is refused says nothing about why.</summary>
    /// <returns>As <see cref="FolderExportCheck.State"/>, or <c>failed</c> if the server did not answer.</returns>
    Task<string> CheckExportAsync(Guid folderId);

    Task EmptyFolderAsync(Guid folderId);

    /// <summary>How full the own mailbox is. Null if nobody can tell now.</summary>
    Task<MailboxStorage?> GetStorageAsync(Guid accountId);

    Task MarkFolderReadAsync(Guid folderId);
}
