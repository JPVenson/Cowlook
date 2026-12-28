using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="MailboxCreatedAt">
/// Tells the mailbox from another one that was created later under the same address. Only compared for equality.
/// </param>
public sealed record PrincipalDto(
    PrincipalId Id, string BackEndId, string Subject, string? DisplayName, DateTimeOffset CreatedAt, string? MailboxCreatedAt = null);
