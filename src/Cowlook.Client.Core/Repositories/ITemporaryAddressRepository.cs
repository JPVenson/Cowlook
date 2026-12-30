using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ITemporaryAddressRepository
{
    Task<TemporaryAddressList> ListAsync(Guid accountId, CancellationToken cancellationToken);

    Task<TemporaryAddressList> AddAsync(Guid accountId, TemporaryAddressRequest request, CancellationToken cancellationToken);

    Task<TemporaryAddressList> ChangeAsync(Guid accountId, string address, TemporaryAddressRequest request, CancellationToken cancellationToken);

    Task<TemporaryAddressList> DeleteAsync(Guid accountId, string address, CancellationToken cancellationToken);
}
