namespace Cowlook.Core.Rendering;

/// <param name="OpenAsync">
/// Opens the content. The stream has to be seekable; the composer reads it once, encodes while writing and disposes it.
/// </param>
public sealed record OutgoingAttachment(string Name, string MediaType, Func<CancellationToken, Task<Stream>> OpenAsync)
{
    /// <summary>
    /// Set for an image the HTML shows through this cid. An image the HTML does not mention is sent as an ordinary attachment.
    /// </summary>
    public string? ContentId { get; init; }
}
