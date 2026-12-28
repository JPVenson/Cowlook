using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services;

/// <summary>Takes access away when mailcow has done so.</summary>
public interface IAccessService
{
    /// <summary>Ends every session of the person and forgets the app password.</summary>
    /// <param name="grantReason">A constant of <see cref="Core.Broker.GrantEndReasons"/>.</param>
    Task EndAsync(AccountScope scope, string grantId, string grantReason, CancellationToken cancellationToken);
}
