using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Repositories;

public sealed class HttpEventRepository(ApiClient api) : IEventRepository
{
    public async IAsyncEnumerable<ServerEvent> ListenAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var response = await api.OpenAsync(Routes.Stream, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(cancellationToken))
        {
            yield return item.EventType switch
            {
                "state" => new(States: JsonSerializer.Deserialize(item.Data, CowlookJsonContext.Default.StateVector)),
                "change" => new(Change: JsonSerializer.Deserialize(item.Data, CowlookJsonContext.Default.ChangeEvent)),
                "session" => new(HasEnded: true),
                _ => new()
            };
        }
    }

    public Task<StateVector> GetStatesAsync(CancellationToken cancellationToken) =>
        api.GetAsync(Routes.States, CowlookJsonContext.Default.StateVector, cancellationToken);
}
