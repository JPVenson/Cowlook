namespace Cowlook.Core.Providers;

/// <summary>Where a synchronisation stopped. The store keeps it verbatim, only the provider that made it can read it.</summary>
public sealed record SyncCheckpoint(string Provider, int Version, string Payload);
