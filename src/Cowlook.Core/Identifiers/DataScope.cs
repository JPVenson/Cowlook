namespace Cowlook.Core.Identifiers;

/// <summary>
/// Names the principal whose rows the current unit of work can see. The database context filters every
/// owned table by it. Until sign-in or session validation has bound a principal, no owned row is visible.
/// </summary>
public sealed class DataScope
{
    public PrincipalId PrincipalId { get; private set; }

    public void Bind(PrincipalScope scope)
    {
        if (PrincipalId != default && PrincipalId != scope.PrincipalId)
        {
            throw new InvalidOperationException("A unit of work cannot change its principal.");
        }

        PrincipalId = scope.PrincipalId;
    }
}
