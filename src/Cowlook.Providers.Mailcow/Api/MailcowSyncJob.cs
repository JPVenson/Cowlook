namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Mailbox">Where the mail goes.</param>
/// <param name="ExitStatus">What imapsync has said, such as <c>EXIT_AUTHENTICATION_FAILURE_USER1</c>.</param>
internal sealed record MailcowSyncJob(
    int Id, string Mailbox, int SourceId, string SourceName, string UserName, bool IsActive, bool IsRunning, bool HasRun, bool HasSucceeded, string? ExitStatus, int IntervalMinutes, int MaxAgeDays, string Folder);
