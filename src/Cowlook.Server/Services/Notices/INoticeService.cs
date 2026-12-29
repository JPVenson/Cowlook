using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Notices;

/// <summary>Whether this browser is told about new mail and reminders while no tab of cowlook is open.</summary>
public interface INoticeService
{
    Task<NoticeTargetResponse> GetAsync(SessionDto session, CancellationToken cancellationToken);

    /// <summary>Notes the browser of this session. Doing it again takes the place of the first time.</summary>
    /// <exception cref="RequestRefusedException">The address or the key cannot be used.</exception>
    Task<NoticeTargetResponse> SetAsync(SessionDto session, NoticeTargetRequest request, CancellationToken cancellationToken);

    Task RemoveAsync(SessionDto session, CancellationToken cancellationToken);

    /// <summary>Sends an example to this browser.</summary>
    /// <returns>Whether the push service has taken it.</returns>
    Task<bool> TryAsync(SessionDto session, CancellationToken cancellationToken);
}
