using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IAccountRepository
{
    Task<IReadOnlyList<AccountDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <summary>Lists the accounts of every principal on one back end. For start-up work only, never for a request.</summary>
    Task<IReadOnlyList<AccountScope>> ListScopesByBackEndAsync(string backEndId, CancellationToken cancellationToken);

    void Add(AccountDto account);
}
