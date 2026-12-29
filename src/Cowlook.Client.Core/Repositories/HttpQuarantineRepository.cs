using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpQuarantineRepository(ApiClient api) : IQuarantineRepository
{
    public async Task<IReadOnlyList<QuarantineItem>> ListAsync(Guid accountId, CancellationToken cancellationToken) =>
        (await api.GetAsync(PathOf(accountId), CowlookJsonContext.Default.QuarantineList, cancellationToken)).Items;

    public Task<QuarantinePreview> PreviewAsync(Guid accountId, int id, CancellationToken cancellationToken) =>
        api.GetAsync($"{PathOf(accountId)}/{id}/{Routes.QuarantinePreview}", CowlookJsonContext.Default.QuarantinePreview, cancellationToken);

    public Task ReleaseAsync(Guid accountId, int id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{PathOf(accountId)}/{id}/{Routes.QuarantineRelease}", cancellationToken);

    public Task DeleteAsync(Guid accountId, int id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{PathOf(accountId)}/{id}", cancellationToken);

    private static string PathOf(Guid accountId) => $"{Routes.Accounts}/{accountId}/{Routes.Quarantine}";
}
