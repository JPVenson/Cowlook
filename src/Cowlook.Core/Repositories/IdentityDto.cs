using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>An address with a name and a signature that somebody writes with.</summary>
/// <param name="Origin"><c>system</c> for the mailbox itself, <c>user</c>, or <c>remembered</c> for a typed address that was used.</param>
public sealed record IdentityDto(
    Guid Id,
    AccountId AccountId,
    string Address,
    string? DisplayName,
    string? ReplyTo,
    string Origin,
    bool IsDefault,
    Guid? SignatureForNew,
    Guid? SignatureForReply,
    DateTimeOffset? LastUsedAt);
