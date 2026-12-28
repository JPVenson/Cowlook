using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public interface IEventRepository
{
    /// <summary>What the server tells for as long as the connection holds. The end is not an error.</summary>
    IAsyncEnumerable<ServerEvent> ListenAsync(CancellationToken cancellationToken);

    Task<StateVector> GetStatesAsync(CancellationToken cancellationToken);
}
