using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IKeyRepository
{
    Task<KeyList> ListAsync(CancellationToken cancellationToken);

    Task<KeyList> ImportAsync(KeyImportRequest request, CancellationToken cancellationToken);

    Task<KeyList> CreateAsync(KeyCreateRequest request, CancellationToken cancellationToken);

    Task<KeyList> UnlockAsync(Guid id, string passphrase, CancellationToken cancellationToken);

    Task<KeyList> LockAsync(Guid id, CancellationToken cancellationToken);

    Task<KeyList> ConfirmAsync(Guid id, bool isConfirmed, CancellationToken cancellationToken);

    Task<KeyList> DeleteAsync(Guid id, CancellationToken cancellationToken);

    Task<KeyFile> ExportAsync(Guid id, string passphrase, CancellationToken cancellationToken);
}
