using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IGroupwareAccountRepository
{
    /// <returns>Null until the calendar server has been asked for the first time.</returns>
    Task<GroupwareAccountDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken);

    Task PutAsync(AccountScope scope, GroupwareAccountDto account, CancellationToken cancellationToken);
}
