using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ISessionRepository
{
    Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken);

    Task SignOutAsync(CancellationToken cancellationToken);
}
