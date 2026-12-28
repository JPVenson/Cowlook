namespace Cowlook.Core.Rendering;

/// <param name="PartId">The part specifier of IMAP, such as 2.1.</param>
/// <param name="Name">Safe as a file name: no path, no control or bidirectional characters, at most 255 bytes.</param>
/// <param name="MediaType">As declared by the sender. Never answer a request with it (10-security, 6).</param>
/// <param name="Size">Bytes after decoding, estimated from the encoded length.</param>
/// <param name="IsInline">Shown inside the body. Before the body is rendered this is an assumption from the structure.</param>
/// <param name="IsMessage">An embedded message (message/rfc822).</param>
public sealed record MessageAttachment(
    string PartId, string Name, string MediaType, long Size, string? ContentId, bool IsInline, bool IsMessage);
