namespace Cowlook.Core.Calendar;

/// <param name="Uri">An external web link, never fetched by the server. Null for inline data and for every other scheme.</param>
/// <param name="InlineLength">Approximate number of bytes of inline data.</param>
public sealed record AttachmentRef(string? Uri, string? MediaType, string? FileName, long? InlineLength);
