using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpProtectionRepository(ApiClient api) : IProtectionRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<MailProtection> GetAsync(Guid accountId, CancellationToken cancellationToken) => api.GetAsync(PathOf(accountId), Contract.MailProtection, cancellationToken);

    public Task<MailProtection> ChangeAsync(Guid accountId, MailProtectionPatch patch, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Patch, PathOf(accountId), patch, Contract.MailProtectionPatch, Contract.MailProtection, cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.Protection}";
}
