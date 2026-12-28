namespace Cowlook.Core.Rendering;

/// <summary>An image part that the HTML body can show through a cid address.</summary>
/// <param name="PartId">The part specifier of IMAP, such as 2.1.</param>
/// <param name="ContentId">Without angle brackets.</param>
/// <param name="MediaType">Detected from the first bytes with <see cref="RasterImage.Detect"/>, never the declared type.</param>
public sealed record InlineImage(string PartId, string ContentId, string MediaType);
