namespace Cowlook.Persistence.Entities;

/// <summary>cache.folder: what the back end said about a folder. Rebuildable.</summary>
internal sealed class FolderEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public Guid? ParentId { get; set; }
    public required string Name { get; set; }
    public int Total { get; set; }
    public int Unread { get; set; }
    public bool IsSelectable { get; set; } = true;
    public long UpdatedChange { get; set; }
    public ContainerEntity? Container { get; init; }
}
