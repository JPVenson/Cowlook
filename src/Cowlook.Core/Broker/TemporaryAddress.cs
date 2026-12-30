namespace Cowlook.Core.Broker;

/// <summary>An address mailcow has made up for a mailbox, to be given to somebody who should not have the real one.</summary>
/// <param name="EndsAt">When mailcow stops taking mail for it, or null for never.</param>
public sealed record TemporaryAddress(string Address, string? Description, DateTimeOffset CreatedAt, DateTimeOffset? EndsAt);
