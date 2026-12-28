using System.Collections.Concurrent;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Sync;

/// <summary>The accounts at work, each with one actor. Every actor is stopped once, and after the set was closed none starts any more.</summary>
/// <param name="reportFailure">Is told why an actor did not stop properly.</param>
internal sealed class ActorSet<TActor>(Func<AccountScope, TActor> start, Action<Exception> reportFailure)
    where TActor : class, IAsyncDisposable
{
    // Lazy, because the dictionary may ask for a new value twice at the same moment, and an actor begins to work as soon as it exists.
    private readonly ConcurrentDictionary<AccountId, Lazy<TActor>> _actors = new();
    private readonly Lock _gate = new();
    private volatile bool _isClosed;
    private Task? _closing;

    public IEnumerable<TActor> Running => _actors.Values.Where(actor => actor.IsValueCreated).Select(actor => actor.Value);

    public TActor? Find(AccountId accountId) => _actors.TryGetValue(accountId, out var actor) && actor.IsValueCreated ? actor.Value : null;

    /// <summary>The actor of an account, or null if the set is closed.</summary>
    public TActor? GetOrStart(AccountScope scope)
    {
        var actor = _actors.GetOrAdd(scope.AccountId, _ => new(() => start(scope)));

        // In this order: whoever does not see the end here has added the actor early enough to be found by it.
        return _isClosed ? null : actor.Value;
    }

    public Task StopAsync(AccountId accountId) => _actors.TryRemove(accountId, out var actor) ? StopAsync(actor.Value) : Task.CompletedTask;

    /// <summary>Whoever asks a second time waits for the same end.</summary>
    public Task CloseAsync()
    {
        lock (_gate)
        {
            _isClosed = true;
            return _closing ??= Task.WhenAll(_actors.Keys.ToArray().Select(StopAsync));
        }
    }

    private async Task StopAsync(TActor actor)
    {
        try
        {
            await actor.DisposeAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            reportFailure(exception);
        }
    }
}
