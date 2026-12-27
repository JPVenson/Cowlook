using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

public interface ISessionRepository
{
    /// <summary>
    /// Finds a session, also one that has ended. This lookup establishes the scope, so it cannot require one.
    /// </summary>
    Task<SessionDto?> FindBySecretAsync(ReadOnlyMemory<byte> secretHash, CancellationToken cancellationToken);

    /// <summary>Lists the sessions that have not ended, newest first.</summary>
    Task<IReadOnlyList<SessionDto>> ListActiveAsync(PrincipalScope scope, CancellationToken cancellationToken);

    void Add(SessionDto session, ReadOnlyMemory<byte> secretHash);

    Task RecordActivityAsync(PrincipalScope scope, SessionId sessionId, DateTimeOffset at, CancellationToken cancellationToken);

    Task EndAsync(PrincipalScope scope, SessionId sessionId, string reason, DateTimeOffset at, CancellationToken cancellationToken);

    Task EndAllAsync(PrincipalScope scope, string reason, DateTimeOffset at, CancellationToken cancellationToken);
}
