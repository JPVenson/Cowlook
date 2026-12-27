using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

public interface IFolderService
{
    /// <summary>Lists the folders of the given accounts, or of all accounts of the principal if none is named.</summary>
    /// <exception cref="ResourceNotFoundException">One of the accounts is unknown or belongs to somebody else.</exception>
    Task<IReadOnlyList<FolderSummary>> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<AccountId> accountIds, CancellationToken cancellationToken);
}
