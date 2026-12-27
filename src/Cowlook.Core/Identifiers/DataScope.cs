namespace Cowlook.Core.Identifiers;

/// <summary>
/// Names whose rows the current unit of work can see. The database context filters every owned table by it. Until
/// sign-in, session validation or a job has bound it, no owned row is visible.
/// </summary>
public sealed class DataScope
{
    private bool _isBound;

    public PrincipalId PrincipalId { get; private set; }

    /// <summary>The only visible account of the principal, or null for all of them.</summary>
    public AccountId? AccountId { get; private set; }

    public void Bind(PrincipalScope scope) => Bind(scope.PrincipalId, accountId: null);

    public void Bind(SystemScope scope) => Bind(scope.Account.PrincipalId, scope.Account.AccountId);

    public bool Includes(PrincipalScope scope) => _isBound && PrincipalId == scope.PrincipalId;

    public bool Includes(AccountScope scope) =>
        Includes(new PrincipalScope(scope.PrincipalId)) && (AccountId is null || AccountId == scope.AccountId);

    private void Bind(PrincipalId principalId, AccountId? accountId)
    {
        if (_isBound && (PrincipalId != principalId || AccountId != accountId))
        {
            throw new InvalidOperationException("A unit of work cannot change whose data it sees.");
        }

        (_isBound, PrincipalId, AccountId) = (true, principalId, accountId);
    }
}
