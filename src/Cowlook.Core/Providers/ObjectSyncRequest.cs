namespace Cowlook.Core.Providers;

/// <param name="CollectionKey">The calendar or address book.</param>
/// <param name="Checkpoint">The one of the last complete pass, null for the first.</param>
/// <param name="ChangeMarker">
/// The marker from the list of collections, if the caller has just read it. The provider then answers without a request
/// when nothing changed.
/// </param>
/// <param name="CompareAll">Compare every version even if the marker says that nothing changed.</param>
public sealed record ObjectSyncRequest(
    string CollectionKey, SyncCheckpoint? Checkpoint, string? ChangeMarker, bool CompareAll, ICachedObjectView Cache);
