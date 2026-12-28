namespace Cowlook.Contracts;

/// <summary>A conversation, seen from the folders of the list.</summary>
/// <param name="MessageCount">Messages in these folders.</param>
/// <param name="TotalCount">Messages in all folders.</param>
/// <param name="Senders">Up to five names, the latest first.</param>
public sealed record ThreadSummary(
    int MessageCount,
    int TotalCount,
    int UnreadCount,
    IReadOnlyList<string> Senders,
    bool HasAttachments,
    bool HasInvitation,
    bool IsFlagged,
    bool IsPinned,
    string Importance,
    DateTimeOffset LatestAt);
