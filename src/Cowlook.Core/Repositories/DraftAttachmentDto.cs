using Cowlook.Core.Identifiers;

namespace Cowlook.Core.Repositories;

/// <param name="ContentId">Set for a picture inside of the text.</param>
/// <param name="SourceId">The message it is taken from, or null for an uploaded file.</param>
public sealed record DraftAttachmentDto(
    Guid Id, string Name, string MediaType, long Size, string? ContentId, MessageId? SourceId = null, string? SourcePart = null);
