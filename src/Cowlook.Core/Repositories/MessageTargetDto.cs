using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Where a message is at the server, and which marks it has.</summary>
public sealed record MessageTargetDto(MessageId Id, ThreadId ThreadId, AccountScope Account, FolderId FolderId, string Path, long UidValidity, long Uid,
    bool IsSeen, bool IsFlagged, bool IsPinned, IReadOnlyList<string> Keywords);
