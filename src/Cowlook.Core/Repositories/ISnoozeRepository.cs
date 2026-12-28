using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ISnoozeRepository
{
    /// <summary>Notes when a message comes back. An older note about the same message is void.</summary>
    Task PutAsync(SnoozeDto snooze, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>What comes back by the time given, for everybody. For the worker only.</summary>
    Task<IReadOnlyList<SnoozeDto>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
