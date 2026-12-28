using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>Where a message is at the server.</summary>
public sealed record MessageTargetDto(MessageId Id, ThreadId ThreadId, AccountScope Account, FolderId FolderId, string Path, long UidValidity, long Uid);
