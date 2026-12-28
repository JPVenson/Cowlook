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

    Task SignOutAsync(SessionDto session, CancellationToken cancellationToken);

    /// <summary>Ends every session and takes back the access that work in the background needs (D-124).</summary>
    Task SignOutEverywhereAsync(PrincipalScope scope, CancellationToken cancellationToken);
}
