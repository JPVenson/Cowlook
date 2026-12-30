namespace Cowlook.Contracts;

/// <summary>What the server clears away once a day. See <see cref="CleanUpRequest"/>.</summary>
/// <param name="Removed">How many messages so far.</param>
public sealed record CleanUp(Guid Id, Guid FolderId, string Kind, string? Sender, int Days, DateTimeOffset? LastRunAt, int Removed);
