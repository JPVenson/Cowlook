using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services;

public interface IEventStreamService
{
    /// <summary>Writes events until the browser goes away or the session ends.</summary>
    Task WriteAsync(SessionDto session, Stream target, CancellationToken cancellationToken);
}
