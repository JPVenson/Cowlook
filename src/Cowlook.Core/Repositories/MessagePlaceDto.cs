using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What the order of a list depends on, without the message itself.</summary>
/// <param name="SortText">Set if the list is sorted by text.</param>
public readonly record struct MessagePlaceDto(
    MessageId Id, ThreadId ThreadId, FolderId FolderId, DateTimeOffset ReceivedAt, bool IsPinned, string? SortText = null, long SortNumber = 0);
