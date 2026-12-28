using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ISnoozeRepository
{
    void Add(SnoozeDto snooze);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>What comes back by the time given, for everybody. For the worker only.</summary>
    Task<IReadOnlyList<SnoozeDto>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
