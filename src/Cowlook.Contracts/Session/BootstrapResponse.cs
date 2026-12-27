namespace Cowlook.Contracts;

/// <summary>Everything the client needs for its first screen.</summary>
/// <param name="States">Never newer than the data beside it, so a change in between is noticed and not lost.</param>
public sealed record BootstrapResponse(
    SessionResponse Session,
    IReadOnlyList<AccountSummary> Accounts,
    IReadOnlyList<FolderSummary> Folders,
    SettingsDocument Settings,
    StateVector States);
