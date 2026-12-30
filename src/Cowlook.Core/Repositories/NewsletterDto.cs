using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="Address">In lower case.</param>
public sealed record NewsletterDto(string Address, string? Name, int Count, int UnreadCount, DateTimeOffset LatestAt, MessageId LatestId);
