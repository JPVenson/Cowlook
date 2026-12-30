using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ICleanUpRepository
{
    Task<NewsletterList> ListNewslettersAsync(Guid accountId, CancellationToken cancellationToken);

    Task<CleanUpList> ListAsync(Guid accountId, CancellationToken cancellationToken);

    Task<CleanUpList> AddAsync(Guid accountId, CleanUpRequest request, CancellationToken cancellationToken);

    Task<CleanUpList> DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken);
}
