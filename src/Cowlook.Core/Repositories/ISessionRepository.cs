using Cowlook.Core.Identifiers;
using Cowlook.Core.Sessions;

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

    /// <returns>Whether the person had such a session and it had not ended.</returns>
    Task<bool> EndAsync(PrincipalScope scope, SessionId sessionId, string reason, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Ends every session, of whoever, that has passed a time limit. For the sweeper only.</summary>
    Task<IReadOnlyList<SessionDto>> EndExpiredAsync(SessionPolicy policy, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Forgets sessions, of whoever, that ended before the time given. For the sweeper only.</summary>
    Task DeleteEndedAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <returns>How many sessions ended.</returns>
    Task<int> EndAllAsync(PrincipalScope scope, string reason, DateTimeOffset at, CancellationToken cancellationToken);
}
