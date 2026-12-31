using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="ContentId">Set for a picture inside of the text.</param>
/// <param name="SourceId">The message it is taken from, or null for an uploaded file.</param>
/// <param name="SourcePart">The part of that message, or <see cref="WholeMessage"/>. Without a message <see cref="OfSignature"/> or null.</param>
public sealed record DraftAttachmentDto(
    Guid Id, string Name, string MediaType, long Size, string? ContentId, MessageId? SourceId = null, string? SourcePart = null)
{
    public const string WholeMessage = "";

    /// <summary>The copy of a picture a signature or a template shows. In a message without formatting it has no place.</summary>
    public const string OfSignature = "signature";
}
