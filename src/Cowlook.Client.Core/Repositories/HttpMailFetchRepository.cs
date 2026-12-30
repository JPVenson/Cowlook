using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpMailFetchRepository(ApiClient api) : IMailFetchRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<MailFetchList> ListAsync(Guid accountId, CancellationToken cancellationToken) => api.GetAsync(PathOf(accountId), Contract.MailFetchList, cancellationToken);

    public Task<MailFetchList> AddAsync(Guid accountId, MailFetchRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, PathOf(accountId), request, Contract.MailFetchRequest, Contract.MailFetchList, cancellationToken);

    public Task<MailFetchList> ChangeAsync(Guid accountId, int id, MailFetchPatch patch, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Patch, $"{PathOf(accountId)}/{id}", patch, Contract.MailFetchPatch, Contract.MailFetchList, cancellationToken);

    public Task<MailFetchList> DeleteAsync(Guid accountId, int id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{PathOf(accountId)}/{id}", body: null, Contract.MailFetchList, cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.MailFetches}";
}
