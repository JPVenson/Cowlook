using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IQuarantineRepository
{
    Task<IReadOnlyList<QuarantineItem>> ListAsync(Guid accountId, CancellationToken cancellationToken);

    Task<QuarantinePreview> PreviewAsync(Guid accountId, int id, CancellationToken cancellationToken);

    Task ReleaseAsync(Guid accountId, int id, CancellationToken cancellationToken);

    Task DeleteAsync(Guid accountId, int id, CancellationToken cancellationToken);
}
