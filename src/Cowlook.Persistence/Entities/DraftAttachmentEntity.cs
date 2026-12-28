namespace Cowlook.Persistence.Entities;

/// <summary>core.draft_attachment: a file on disk, or a reference to a part of another message.</summary>
internal sealed class DraftAttachmentEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid DraftId { get; init; }
    public required string Name { get; init; }
    public required string MediaType { get; init; }
    public required long Size { get; init; }
    public string? ContentId { get; init; }
    public Guid? SourceId { get; init; }
    public string? SourcePart { get; init; }
    public AccountEntity? Account { get; init; }
}
