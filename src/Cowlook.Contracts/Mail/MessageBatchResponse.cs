namespace Cowlook.Contracts;

/// <param name="Done">Number of messages, those included that needed nothing.</param>
public sealed record MessageBatchResponse(int Done, IReadOnlyList<MessageResult> Results);
