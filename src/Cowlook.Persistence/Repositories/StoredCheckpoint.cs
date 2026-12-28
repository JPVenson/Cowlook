using System.Text.Json;
using Cowlook.Core.Providers;

namespace Cowlook.Persistence.Repositories;

/// <summary>A checkpoint in one column.</summary>
internal static class StoredCheckpoint
{
    public static string? Write(SyncCheckpoint? checkpoint) => checkpoint is null ? null : JsonSerializer.Serialize(checkpoint);

    public static SyncCheckpoint? Read(string? text) => text is null ? null : JsonSerializer.Deserialize<SyncCheckpoint>(text);
}
