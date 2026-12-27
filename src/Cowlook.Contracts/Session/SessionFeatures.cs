namespace Cowlook.Contracts;

public sealed record SessionFeatures(
    bool ClientErrorReports = true,
    bool DesktopNotifications = true,
    bool ExternalSenderTag = true,
    bool InlinePreviews = true,
    bool QuoteEditing = true,
    bool RemoteContent = true,
    bool SenderAllowList = true);
