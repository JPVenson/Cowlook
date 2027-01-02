using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IDmarcRepository
{
    Task<DmarcOverview> GetAsync(Guid accountId, string? domain, int days, CancellationToken cancellationToken);

    Task<DmarcOverview> SetUpAsync(Guid accountId, DmarcSetupRequest request, CancellationToken cancellationToken);

    Task EndAsync(Guid accountId, CancellationToken cancellationToken);
}
