namespace Cowlook.Contracts;

/// <summary>An address the mail server has made up for somebody who should not have the real one. Its mail comes into the same mailbox.</summary>
/// <param name="Description">What it is for.</param>
/// <param name="EndsAt">After this nothing sent to it arrives. Null for never.</param>
public sealed record TemporaryMailAddress(string Address, string? Description, DateTimeOffset CreatedAt, DateTimeOffset? EndsAt);
