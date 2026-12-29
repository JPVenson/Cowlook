using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IAccountRepository
{
    /// <summary>The account somebody signs in with comes first.</summary>
    Task<IReadOnlyList<AccountDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Lists the accounts of every principal on one back end. For start-up work only, never for a request.</summary>
    Task<IReadOnlyList<AccountScope>> ListScopesByBackEndAsync(string backEndId, CancellationToken cancellationToken);

    void Add(AccountDto account);

    /// <summary>Removes an account with everything cowlook keeps of it.</summary>
    Task DeleteAsync(AccountScope scope, CancellationToken cancellationToken);
}
