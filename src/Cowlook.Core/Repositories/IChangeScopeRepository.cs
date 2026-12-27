using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>
/// Change counters (D-20). A transaction that changes tracked rows advances the counter of its scope first.
/// The row lock then serialises all writers of that scope until the commit.
/// </summary>
public interface IChangeScopeRepository
{
    /// <summary>Reads the counters of the principal and of all its accounts in one snapshot.</summary>
    Task<IReadOnlyList<ChangeScopeDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    void Add(PrincipalScope scope);

    void Add(AccountScope scope);

    /// <returns>The new counter value, to be stored with every row the transaction changes.</returns>
    Task<long> AdvanceAsync(PrincipalScope scope, string changedType, CancellationToken cancellationToken);

    /// <inheritdoc cref="AdvanceAsync(PrincipalScope, string, CancellationToken)"/>
    Task<long> AdvanceAsync(AccountScope scope, string changedType, CancellationToken cancellationToken);
}
