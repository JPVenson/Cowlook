namespace Cowlook.Persistence.Entities;

/// <summary>cache.folder: what the server says about a folder, and how far it has been read. Rebuildable.</summary>
internal sealed class FolderEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public Guid? ParentId { get; set; }
    public required string Name { get; set; }
    public int Total { get; set; }
    public int Unread { get; set; }
    public bool IsSelectable { get; set; } = true;
    public bool IsShared { get; set; }

    /// <summary>Flags of <see cref="Core.Mail.FolderRights"/>, for folders of others.</summary>
    public int? Rights { get; set; }
    public long UpdatedChange { get; set; }

    /// <summary>Moves with every change of the messages, back-filling included.</summary>
    public long ContentChange { get; set; }

    public long? UidValidity { get; set; }
    public long? UidNext { get; set; }
    public long? HighestModSeq { get; set; }
    public long? CoveredFrom { get; set; }
    public string? SyncedToken { get; set; }
    public ContainerEntity? Container { get; init; }
}
