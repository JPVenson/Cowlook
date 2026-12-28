using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What a conversation needs to know about each of its messages.</summary>
public sealed record ThreadMemberDto(
    ThreadId ThreadId, MessageId Id, FolderId FolderId, DateTimeOffset ReceivedAt, string? From, bool IsSeen, bool IsFlagged, bool IsPinned,
    bool HasAttachments, bool HasInvitation, int Importance, bool IsAnswered, bool IsForwarded, bool IsDraft);
