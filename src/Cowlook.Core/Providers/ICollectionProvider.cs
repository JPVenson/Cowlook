namespace Cowlook.Core.Providers;

/// <summary>
/// Reading and writing the resources of calendars, task lists and address books. Methods return snapshots and throw
/// <see cref="ProviderException"/>. A token means that the result is no longer wanted; a request on its way is not aborted.
/// If the connection is lost during a write, the resource is read first, and the write is repeated once only if it had no
/// effect.
/// </summary>
public interface ICollectionProvider
{
    /// <summary>Yields what changed since the checkpoint. The last batch carries the new checkpoint.</summary>
    IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken);

    Task<ObjectFetchResult> FetchAsync(
        string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>Stores a new resource and never replaces an existing one.</summary>
    Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken);

    /// <summary>Replaces a resource if it still has the given version.</summary>
    Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken);

    /// <summary>Deletes a resource if it still has the given version.</summary>
    Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken);
}
