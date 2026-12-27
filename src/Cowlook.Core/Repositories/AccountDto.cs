using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public sealed record AccountDto(
    AccountId Id,
    PrincipalId PrincipalId,
    string BackEndId,
    string BackEndType,
    string Subject,
    string Address,
    string? DisplayName,
    bool IsPrimary,
    DateTimeOffset CreatedAt)
{
    public AccountScope Scope => new(PrincipalId, Id);
}
