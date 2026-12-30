using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;

namespace Cowlook.Core.Repositories;

/// <summary>What a list shows of a message.</summary>
/// <param name="To">The first recipients. <paramref name="ToCount"/> tells how many there are.</param>
/// <param name="Preview">Null if it has not been fetched yet.</param>
public sealed record MessageDto(
    MessageId Id,
    AccountId AccountId,
    FolderId FolderId,
    ThreadId ThreadId,
    long Uid,
    string? Subject,
    RemoteAddress? From,
    IReadOnlyList<RemoteAddress> To,
    int ToCount,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? SentAt,
    long Size,
    string? Preview,
    bool IsSeen,
    bool IsFlagged,
    bool IsPinned,
    bool IsAnswered,
    bool IsForwarded,
    bool IsDraft,
    int Importance,
    bool HasAttachments,
    string? InvitationMethod,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string>? Files = null);
