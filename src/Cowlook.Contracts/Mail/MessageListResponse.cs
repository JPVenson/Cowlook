namespace Cowlook.Contracts;

/// <summary>Messages in the order of their ids in the request. Unknown ones are missing.</summary>
public sealed record MessageListResponse(IReadOnlyList<MessageSummary> Items);
