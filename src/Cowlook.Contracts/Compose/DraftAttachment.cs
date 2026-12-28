namespace Cowlook.Contracts;

/// <param name="IsInline">A picture inside of the text.</param>
/// <param name="Url">Where the editor gets the picture from, or null for a file.</param>
public sealed record DraftAttachment(Guid Id, string Name, string MediaType, long Size, bool IsInline, string? Url = null);
