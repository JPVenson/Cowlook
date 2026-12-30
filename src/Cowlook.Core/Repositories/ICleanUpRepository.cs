using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <summary>What the server clears away for people once a day.</summary>
public interface ICleanUpRepository
{
    Task<IReadOnlyList<CleanUpDto>> ListAsync(AccountScope scope, CancellationToken cancellationToken);

    /// <summary>Adds one. It takes the place of another one with the same folder, sender and kind.</summary>
    Task PutAsync(CleanUpDto cleanUp, CancellationToken cancellationToken);

    /// <param name="removed">How many messages this time.</param>
    Task NoteRunAsync(AccountScope scope, Guid id, DateTimeOffset at, int removed, CancellationToken cancellationToken);

    Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken);

    /// <summary>What has not run since the time given, for everybody. For the worker only.</summary>
    Task<IReadOnlyList<CleanUpDto>> ListDueAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
