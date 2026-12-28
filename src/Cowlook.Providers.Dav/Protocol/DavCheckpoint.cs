using System.Globalization;
using Cowlook.Core.Providers;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>The content of a <see cref="SyncCheckpoint"/>.</summary>
/// <param name="Value">The change token or the collection tag. Null if the server has neither.</param>
/// <param name="IsUncertain">
/// The tag was only seconds old, so another change in the same second would not show. The next pass compares again.
/// </param>
internal sealed record DavCheckpoint(DavCheckpointKind Kind, string? Value, bool IsUncertain = false)
{
    private const string Provider = "dav";
    private const int Version = 1;

    /// <returns>Null for a checkpoint of another provider or version. The next pass then compares everything.</returns>
    public static DavCheckpoint? Read(SyncCheckpoint? checkpoint)
    {
        if (checkpoint is not { Provider: Provider, Version: Version } || checkpoint.Payload.Split(':', 2) is not [var kind, var value])
        {
            return null;
        }

        return kind switch
        {
            "token" => new(DavCheckpointKind.Token, value),
            "tag" => new(DavCheckpointKind.Tag, value),
            "tag?" => new(DavCheckpointKind.Tag, value, IsUncertain: true),
            "none" => new(DavCheckpointKind.None, null),
            _ => null
        };
    }

    public SyncCheckpoint Write() => new(Provider, Version, Kind switch
    {
        DavCheckpointKind.Token => "token:" + Value,
        DavCheckpointKind.Tag => (IsUncertain ? "tag?:" : "tag:") + Value,
        _ => "none:"
    });

    /// <summary>The tag as a time, for servers whose tag is one.</summary>
    public long? Seconds => ReadSeconds(Value);

    public static long? ReadSeconds(string? tag) =>
        long.TryParse(tag, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ? seconds : null;
}
