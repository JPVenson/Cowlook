using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ISessionRepository
{
    Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken);

    /// <returns>Where the browser goes now.</returns>
    Task<string> SignOutAsync(bool everywhere, CancellationToken cancellationToken);
}
