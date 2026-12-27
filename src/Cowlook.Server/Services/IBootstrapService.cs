using Cowlook.Contracts;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

public interface IBootstrapService
{
    Task<SessionResponse> GetSessionAsync(SessionDto session, CancellationToken cancellationToken);

    /// <summary>Everything the client needs for its first paint, in one answer.</summary>
    Task<BootstrapResponse> GetAsync(SessionDto session, CancellationToken cancellationToken);
}
