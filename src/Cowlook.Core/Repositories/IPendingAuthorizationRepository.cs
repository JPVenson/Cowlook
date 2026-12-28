namespace Cowlook.Core.Repositories;

/// <summary>Sign-ins under way. They belong to nobody yet, so there is no scope.</summary>
public interface IPendingAuthorizationRepository
{
    void Add(ReadOnlyMemory<byte> stateHash, PendingAuthorizationDto authorization);

    /// <summary>Reads and deletes in one statement, so that nobody can use the same answer twice.</summary>
    Task<PendingAuthorizationDto?> TakeAsync(ReadOnlyMemory<byte> stateHash, CancellationToken cancellationToken);

    Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
