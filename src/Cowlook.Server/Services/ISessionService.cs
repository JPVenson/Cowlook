using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

public interface ISessionService
{
    Task<CreatedSession> CreateAsync(PrincipalScope scope, SessionRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Checks the session of a cookie, notes the activity and opens the data of its principal to the
    /// current request. A session past a time limit ends here.
    /// </summary>
    Task<SessionValidation> ValidateAsync(string secret, CancellationToken cancellationToken);

    /// <summary>Lists every browser the person is signed in with, for the one that asks.</summary>
    Task<SessionList> ListAsync(SessionDto session, CancellationToken cancellationToken);

    Task SignOutAsync(SessionDto session, CancellationToken cancellationToken);

    /// <summary>Ends one session of the person as signing out there would. Its event stream ends with it.</summary>
    /// <exception cref="Core.Errors.ResourceNotFoundException">The person has no such session, or it has ended.</exception>
    Task EndAsync(PrincipalScope scope, Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Ends every session and takes back the access that work in the background needs (D-124).</summary>
    Task SignOutEverywhereAsync(PrincipalScope scope, CancellationToken cancellationToken);
}
