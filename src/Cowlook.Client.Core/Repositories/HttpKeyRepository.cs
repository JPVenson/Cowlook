using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpKeyRepository(ApiClient api) : IKeyRepository
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;

    public Task<KeyList> ListAsync(CancellationToken cancellationToken) => api.GetAsync(Routes.Keys, Contract.KeyList, cancellationToken);

    public Task<KeyList> ImportAsync(KeyImportRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.Keys, request, Contract.KeyImportRequest, Contract.KeyList, cancellationToken);

    public Task<KeyList> CreateAsync(KeyCreateRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.KeyCreate, request, Contract.KeyCreateRequest, Contract.KeyList, cancellationToken);

    public Task<KeyList> UnlockAsync(Guid id, string passphrase, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Keys}/{id}/{Routes.KeyUnlock}", new(passphrase), Contract.KeyPassphrase, Contract.KeyList, cancellationToken);

    public Task<KeyList> LockAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Keys}/{id}/{Routes.KeyLock}", body: null, Contract.KeyList, cancellationToken);

    public Task<KeyList> ConfirmAsync(Guid id, bool isConfirmed, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Patch, $"{Routes.Keys}/{id}", new(isConfirmed), Contract.KeyConfirmation, Contract.KeyList, cancellationToken);

    public Task<KeyList> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Delete, $"{Routes.Keys}/{id}", body: null, Contract.KeyList, cancellationToken);

    public Task<KeyFile> ExportPublicAsync(Guid id, CancellationToken cancellationToken) => api.GetAsync($"{Routes.Keys}/{id}/{Routes.KeyPublic}", Contract.KeyFile, cancellationToken);

    public Task<KeyCheck> CheckAsync(KeyCheckRequest request, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.KeyCheck, request, Contract.KeyCheckRequest, Contract.KeyCheck, cancellationToken);

    public Task<KeyList> AddFromMessageAsync(Guid messageId, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.KeyFromMessage, new(messageId), Contract.KeyMessageRequest, Contract.KeyList, cancellationToken);

    public Task<KeyList> LookUpAsync(string address, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, Routes.KeyLookUp, new(address), Contract.KeyLookUpRequest, Contract.KeyList, cancellationToken);

    public Task<KeyFile> ExportAsync(Guid id, string passphrase, CancellationToken cancellationToken) =>
        api.SendAsync(HttpMethod.Post, $"{Routes.Keys}/{id}/{Routes.KeyExport}", new(passphrase), Contract.KeyPassphrase, Contract.KeyFile, cancellationToken);
}
