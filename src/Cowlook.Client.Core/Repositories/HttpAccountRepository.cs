using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpAccountRepository(ApiClient api) : IAccountRepository
{
    public async Task<IReadOnlyList<AccountSummary>> ListAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.Accounts, CowlookJsonContext.Default.AccountListResponse, cancellationToken)).Items;

    public async Task<IReadOnlyList<LinkableServer>> ListServersAsync(CancellationToken cancellationToken) =>
        (await api.GetAsync(Routes.BackEnds, CowlookJsonContext.Default.LinkableServerList, cancellationToken)).Items;

    public async Task<IReadOnlyList<AccountSummary>> LinkAsync(AccountLinkRequest request, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, Routes.Accounts, request, CowlookJsonContext.Default.AccountLinkRequest, CowlookJsonContext.Default.AccountListResponse, cancellationToken)).Items;

    public async Task<string> AuthorizeAsync(AccountAuthorizeRequest request, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, Routes.AccountAuthorize, request, CowlookJsonContext.Default.AccountAuthorizeRequest, CowlookJsonContext.Default.AccountAuthorizeResponse, cancellationToken)).RedirectUrl;

    public async Task<IReadOnlyList<AccountSummary>> SetPasswordAsync(Guid accountId, AccountPasswordRequest request, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Post, $"{Routes.Accounts}/{accountId}/{Routes.AccountPassword}", request, CowlookJsonContext.Default.AccountPasswordRequest, CowlookJsonContext.Default.AccountListResponse, cancellationToken)).Items;

    public async Task<IReadOnlyList<AccountSummary>> UnlinkAsync(Guid accountId, CancellationToken cancellationToken) => (await api.SendAsync(
        HttpMethod.Delete, $"{Routes.Accounts}/{accountId}", body: null, CowlookJsonContext.Default.AccountListResponse, cancellationToken)).Items;
}
