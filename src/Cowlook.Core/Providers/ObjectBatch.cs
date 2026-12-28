namespace Cowlook.Core.Providers;

/// <summary>One step of a synchronisation. Batches may repeat objects, so the caller applies them as replacements.</summary>
/// <param name="Checkpoint">Only in the last batch. It is stored in the same transaction as that batch.</param>
public sealed record ObjectBatch(
    IReadOnlyList<RemoteObject> Upserts, IReadOnlyList<string> RemovedKeys, SyncCheckpoint? Checkpoint);
