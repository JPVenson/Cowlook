using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpTemporaryAddressRepository(ApiClient api) : ITemporaryAddressRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<TemporaryAddressList> ListAsync(Guid accountId, CancellationToken cancellationToken) => api.GetAsync(PathOf(accountId), Contract.TemporaryAddressList, cancellationToken);

    public Task<TemporaryAddressList> AddAsync(Guid accountId, TemporaryAddressRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, PathOf(accountId), request, Contract.TemporaryAddressRequest, Contract.TemporaryAddressList, cancellationToken);

    public Task<TemporaryAddressList> ChangeAsync(Guid accountId, string address, TemporaryAddressRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Put, $"{PathOf(accountId)}/{Uri.EscapeDataString(address)}", request, Contract.TemporaryAddressRequest, Contract.TemporaryAddressList, cancellationToken);

    public Task<TemporaryAddressList> DeleteAsync(Guid accountId, string address, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{PathOf(accountId)}/{Uri.EscapeDataString(address)}", body: null, Contract.TemporaryAddressList, cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.TemporaryAddresses}";
}
