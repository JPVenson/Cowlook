using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IAccountRepository
{
    Task<IReadOnlyList<AccountSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Mail servers of which accounts can be added.</summary>
    Task<IReadOnlyList<LinkableServer>> ListServersAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AccountSummary>> LinkAsync(AccountLinkRequest request, CancellationToken cancellationToken);

    /// <returns>Where the browser goes, so that the person can agree there.</returns>
    Task<string> AuthorizeAsync(AccountAuthorizeRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccountSummary>> SetPasswordAsync(Guid accountId, AccountPasswordRequest request, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccountSummary>> UnlinkAsync(Guid accountId, CancellationToken cancellationToken);
}
