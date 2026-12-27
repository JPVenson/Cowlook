namespace Cowlook.Contracts;

public sealed record BootstrapResponse(
    SessionResponse Session,
    IReadOnlyList<AccountSummary> Accounts,
    IReadOnlyList<FolderSummary> Folders,
    SettingsDocument Settings,
    IReadOnlyDictionary<string, string> States,
    object? FirstWindow,
    string SyncState = "live");
