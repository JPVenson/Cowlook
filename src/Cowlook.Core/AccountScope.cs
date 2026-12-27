namespace Cowlook.Core;

/// Identifies the authenticated principal for a request. Repositories must receive this value
/// before reading account-owned state, so an id from another account cannot be resolved globally.
public readonly record struct PrincipalScope(Guid PrincipalId)
{
    public static PrincipalScope Empty => new(Guid.Empty);
}

public readonly record struct AccountScope(Guid PrincipalId, Guid AccountId)
{
    public bool IsValid => PrincipalId != Guid.Empty && AccountId != Guid.Empty;
}

public interface IAccountAuthorizer
{
    bool CanAccessAccount(PrincipalScope principal, Guid accountId);
    AccountScope RequireAccount(PrincipalScope principal, Guid accountId);
}
