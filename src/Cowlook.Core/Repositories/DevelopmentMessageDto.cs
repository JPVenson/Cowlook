namespace Cowlook.Core.Repositories;

public sealed record DevelopmentMessageDto(
    Guid Id,
    string Role,
    string Sender,
    string Address,
    string Subject,
    string Text,
    DateTimeOffset ReceivedAt,
    bool IsUnread,
    bool IsFlagged,
    bool IsPinned,
    string ConversationId);
