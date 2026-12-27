using Cowlook.Contracts;

namespace Cowlook.Client.Core;

public interface IMailService
{
    IReadOnlyList<FolderSummary> Folders { get; }
    IReadOnlyList<DemoMessage> Messages { get; }
    Guid SelectedFolderId { get; }
    string MailboxAddress { get; }
    string DisplayName { get; }
    string Theme { get; }
    string Language { get; }
    string Density { get; }
    string ReadingPosition { get; }
    string LeadingElement { get; }
    int PreviewLines { get; }
    bool SenderFirst { get; }
    string RowLayout { get; }
    bool IsReady { get; }
    bool IsLoading { get; }
    bool IsSaving { get; }
    bool HasReadError { get; }
    bool HasWriteError { get; }
    bool IsApplyingAction { get; }
    bool CanUndo { get; }
    Task LoadAsync();
    Task SelectFolderAsync(Guid folderId);
    Task SearchAsync(string search, string filter);
    Task SetThemeAsync(string value);
    Task SetLanguageAsync(string value);
    Task SetReadingPositionAsync(string value);
    Task SetDensityAsync(string value);
    Task SetLeadingElementAsync(string value);
    Task SetPreviewLinesAsync(int value);
    Task SetSenderFirstAsync(bool value);
    Task SetRowLayoutAsync(string value);
    Task ApplyActionAsync(IReadOnlyList<Guid> ids, string action);
    Task UndoLastActionAsync();
    Task SignOutAsync();
}
