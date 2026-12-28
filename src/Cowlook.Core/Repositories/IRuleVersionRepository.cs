using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface IRuleVersionRepository
{
    /// <returns>Null for an account that never had a filter of cowlook.</returns>
    Task<RuleVersionDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <exception cref="ResourceNotFoundException">The account does not exist.</exception>
    Task PutAsync(AccountScope scope, RuleVersionDto version, DateTimeOffset now, CancellationToken cancellationToken);
}
