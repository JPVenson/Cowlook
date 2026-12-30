namespace Cowlook.Contracts;

/// <summary>A sender whose messages say how to leave their list. Junk, trash, sent messages and drafts do not count.</summary>
/// <param name="LatestId">The newest message. It knows how to unsubscribe today.</param>
public sealed record Newsletter(string Address, string? Name, int Count, int UnreadCount, DateTimeOffset LatestAt, Guid LatestId);
