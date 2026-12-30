using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpCleanUpRepository(ApiClient api) : ICleanUpRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<NewsletterList> ListNewslettersAsync(Guid accountId, CancellationToken cancellationToken) =>
        api.GetAsync($"{Routes.Accounts}/{accountId}/{Routes.Newsletters}", Contract.NewsletterList, cancellationToken);

    public Task<CleanUpList> ListAsync(Guid accountId, CancellationToken cancellationToken) => api.GetAsync(PathOf(accountId), Contract.CleanUpList, cancellationToken);

    public Task<CleanUpList> AddAsync(Guid accountId, CleanUpRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, PathOf(accountId), request, Contract.CleanUpRequest, Contract.CleanUpList, cancellationToken);

    public Task<CleanUpList> DeleteAsync(Guid accountId, Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{PathOf(accountId)}/{id}", body: null, Contract.CleanUpList, cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.CleanUps}";
}
