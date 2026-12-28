namespace Cowlook.Contracts;

/// <param name="PartId">Place in the message, for the address of the download.</param>
/// <param name="IsImage">Whether the browser can show it.</param>
public sealed record AttachmentSummary(string PartId, string Name, string MediaType, long Size, bool IsInline, bool IsImage);
