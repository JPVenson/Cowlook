using Cowlook.Contracts;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

public interface IAccountService
{
    Task<IReadOnlyList<AccountSummary>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken);

    /// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such account.</exception>
    Task<MailboxStorage> GetStorageAsync(PrincipalScope scope, Guid accountId, CancellationToken cancellationToken);
}
