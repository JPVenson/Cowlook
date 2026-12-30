namespace Cowlook.Contracts;

/// <param name="PartId">Place in the message, for the address of the download.</param>
/// <param name="IsImage">Whether the browser can show it.</param>
/// <param name="IsText">Whether it can be read as <see cref="AttachmentText"/>.</param>
/// <param name="IsMessage">Whether it can be opened as <see cref="AttachedMessage"/>.</param>
/// <param name="IsPdf">Whether the viewer of the browser can show it.</param>
public sealed record AttachmentSummary(string PartId, string Name, string MediaType, long Size, bool IsInline, bool IsImage, bool IsText = false, bool IsMessage = false, bool IsPdf = false);
