namespace Cowlook.Contracts;

/// <param name="SendAt">When the message leaves instead, or null for now.</param>
public sealed record OutboxReschedule(DateTimeOffset? SendAt = null);
