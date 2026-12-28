using Cowlook.Core.Providers;

namespace Cowlook.Providers.Dav.Tests;

/// <summary>What the store does with the batches of a synchronisation, in memory.</summary>
internal sealed class MemoryCache : ICachedObjectView
{
    public Dictionary<string, RemoteObject> Objects { get; } = new(StringComparer.Ordinal);

    public SyncCheckpoint? Checkpoint { get; private set; }

    public async IAsyncEnumerable<CachedObjectVersion> ReadAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();
        foreach (var item in Objects.Values)
        {
            yield return new(item.Key, item.Version);
        }
    }

    /// <summary>Runs one pass and applies it.</summary>
    public async Task<(IReadOnlyList<string> Upserts, IReadOnlyList<string> Removed)> SyncAsync(
        ICollectionProvider provider, string collection, string? marker = null, bool compareAll = false)
    {
        var upserts = new List<string>();
        var removed = new List<string>();
        await foreach (var batch in provider.SyncAsync(new(collection, Checkpoint, marker, compareAll, this), Xunit.TestContext.Current.CancellationToken))
        {
            upserts.AddRange(batch.Upserts.Select(item => item.Key));
            removed.AddRange(batch.RemovedKeys);
            foreach (var item in batch.Upserts)
            {
                Objects[item.Key] = item;
            }

            foreach (var key in batch.RemovedKeys)
            {
                Objects.Remove(key);
            }

            Checkpoint = batch.Checkpoint ?? Checkpoint;
        }

        return (upserts, removed);
    }
}
