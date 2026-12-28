namespace Cowlook.Contracts;

/// <param name="Messages">All messages of the conversation in all folders, the oldest first.</param>
public sealed record ThreadResponse(Guid Id, IReadOnlyList<MessageSummary> Messages);
