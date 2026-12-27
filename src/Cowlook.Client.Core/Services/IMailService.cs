using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Folders and the open message list.</summary>
public interface IMailService
{
    IReadOnlyList<FolderSummary> Folders { get; }
    IReadOnlyList<DemoMessage> Messages { get; }
    Guid SelectedFolderId { get; }
    bool IsLoading { get; }
    bool IsApplyingAction { get; }
    bool HasReadError { get; }
    bool HasWriteError { get; }
    bool CanUndo { get; }

    /// <summary>Shows the given folders and opens the inbox.</summary>
    Task OpenAsync(IReadOnlyList<FolderSummary> folders);

    Task SelectFolderAsync(Guid folderId);
    Task SearchAsync(string search, string filter);
    Task ApplyActionAsync(IReadOnlyList<Guid> messageIds, string action);
    Task UndoLastActionAsync();
}
