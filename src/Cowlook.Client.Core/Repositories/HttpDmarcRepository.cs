using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpDmarcRepository(ApiClient api) : IDmarcRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<DmarcOverview> GetAsync(Guid accountId, string? domain, int days, CancellationToken cancellationToken) =>
        api.GetAsync($"{PathOf(accountId)}?days={days}{(domain is null ? "" : $"&domain={Uri.EscapeDataString(domain)}")}", Contract.DmarcOverview, cancellationToken);

    public Task<DmarcOverview> SetUpAsync(Guid accountId, DmarcSetupRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Put, PathOf(accountId), request, Contract.DmarcSetupRequest, Contract.DmarcOverview, cancellationToken);

    public Task EndAsync(Guid accountId, CancellationToken cancellationToken) => api.SendAsync(HttpMethod.Delete, PathOf(accountId), cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.Dmarc}";
}
