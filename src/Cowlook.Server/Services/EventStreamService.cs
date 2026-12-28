using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services;

internal sealed class EventStreamService(IStateService states, ChangeHub hub, IMailboxEngine engine, IHostApplicationLifetime application) : IEventStreamService
{
    /// <summary>How often a sign of life is sent. It also keeps the accounts of the person connected.</summary>
    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(20);

    private static readonly TimeSpan CollectFor = TimeSpan.FromMilliseconds(150);

    public async Task WriteAsync(SessionDto session, Stream target, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, application.ApplicationStopping);
        try
        {
            // Listening starts before the states are read, so nothing falls in between.
            var changes = hub.Subscribe(session.PrincipalId, stop.Token);
            engine.NotePresence(session.Scope);
            await SendAsync(target, "state", await states.GetAsync(session.Scope, stop.Token), CowlookJsonContext.Default.StateVector, stop.Token);
            while (true)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                wait.CancelAfter(Heartbeat);
                try
                {
                    await changes.WaitToReadAsync(wait.Token);
                }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested)
                {
                    engine.NotePresence(session.Scope);
                    await SendAsync(target, "event: ping\ndata: {}\n\n", stop.Token);
                    continue;
                }

                await Task.Delay(CollectFor, stop.Token);
                var collected = new Dictionary<(Guid?, string), ChangeEvent>();
                while (changes.TryRead(out var notice))
                {
                    if (notice.EndReason is { } reason && (notice.EndedSession is null || notice.EndedSession == session.Id.Value))
                    {
                        await SendAsync(target, $"event: session\ndata: {{\"status\":\"ended\",\"reason\":\"{reason}\"}}\n\n", stop.Token);
                        return;
                    }

                    if (notice.Change is { } change)
                    {
                        var key = (change.AccountId, change.Type);
                        collected[key] = collected.TryGetValue(key, out var earlier) ? Combine(earlier, change) : change;
                    }
                }

                foreach (var change in collected.Values)
                {
                    await SendAsync(target, "change", change, CowlookJsonContext.Default.ChangeEvent, stop.Token);
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The browser has gone, or the server stops. Either way the client connects again when it needs to.
        }
    }

    private static ChangeEvent Combine(ChangeEvent earlier, ChangeEvent later) => later with
    {
        ContainerIds = earlier.ContainerIds is null || later.ContainerIds is null ? null : [.. earlier.ContainerIds.Union(later.ContainerIds)],
        NewMailIds = earlier.NewMailIds is null ? later.NewMailIds : [.. earlier.NewMailIds.Union(later.NewMailIds ?? [])]
    };

    private static Task SendAsync<T>(Stream target, string name, T data, JsonTypeInfo<T> type, CancellationToken cancellationToken) =>
        SendAsync(target, $"event: {name}\ndata: {JsonSerializer.Serialize(data, type)}\n\n", cancellationToken);

    private static async Task SendAsync(Stream target, string text, CancellationToken cancellationToken)
    {
        await target.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
        await target.FlushAsync(cancellationToken);
    }
}
