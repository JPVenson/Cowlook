using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface ISessionRepository
{
    Task<BootstrapResponse> BootstrapAsync(CancellationToken cancellationToken);

    /// <returns>Where the browser goes now.</returns>
    Task<string> SignOutAsync(bool everywhere, CancellationToken cancellationToken);

    /// <summary>Every browser the person is signed in with.</summary>
    Task<SessionList> ListAsync(CancellationToken cancellationToken);

    /// <summary>Ends one of them.</summary>
    Task EndAsync(Guid sessionId, CancellationToken cancellationToken);

    /// <summary>Whether this browser is told about news while no tab is open.</summary>
    Task<NoticeTargetResponse> GetNoticesAsync(CancellationToken cancellationToken);

    Task<NoticeTargetResponse> SetNoticesAsync(NoticeTargetRequest request, CancellationToken cancellationToken);

    Task RemoveNoticesAsync(CancellationToken cancellationToken);

    /// <summary>Has an example sent.</summary>
    Task<NoticeTestResponse> TryNoticesAsync(CancellationToken cancellationToken);
}
