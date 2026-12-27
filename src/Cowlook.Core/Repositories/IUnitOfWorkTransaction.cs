using Cowlook.Core.Errors;

namespace Cowlook.Core.Repositories;

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    /// <exception cref="DuplicateKeyException">Another writer stored the same unique key first.</exception>
    Task CommitAsync(CancellationToken cancellationToken);
}
