namespace Cowlook.Contracts;

/// <summary>Fictional plain text only. Real message content belongs in the isolated mail frame.</summary>
public sealed record DemoMessage(
    Guid Id,
    string Sender,
    string Address,
    string Subject,
    string Preview,
    DateTimeOffset ReceivedAt,
    bool IsUnread,
    bool IsFlagged,
    string Body,
    bool IsPinned = false,
    string? ConversationId = null);
