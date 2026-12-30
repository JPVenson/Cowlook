namespace Cowlook.Persistence.Entities;

/// <summary>cache.message: what a list shows. Changing marks rewrite only this narrow row.</summary>
internal sealed class MessageEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid FolderId { get; set; }
    public required Guid ThreadId { get; set; }
    public required long Uid { get; set; }
    public required DateTimeOffset ReceivedAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public long Size { get; init; }
    public bool IsSeen { get; set; }
    public bool IsFlagged { get; set; }
    public bool IsAnswered { get; set; }
    public bool IsForwarded { get; set; }
    public bool IsDraft { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsPinned { get; set; }
    public bool HasAttachments { get; init; }

    /// <summary>The names of the first attachments. Known for what was read since they are kept.</summary>
    public string[] Files { get; init; } = [];
    public bool IsToMe { get; init; }
    public string? InvitationMethod { get; init; }

    /// <summary>It says how to leave the list it was sent to. Known for what was read since this is asked for.</summary>
    public bool IsNewsletter { get; init; }
    public short Importance { get; init; }
    public string[] Keywords { get; set; } = [];
    public string? FromName { get; init; }
    public string? FromAddress { get; init; }
    public AddressColumn[] ToSummary { get; init; } = [];
    public int ToCount { get; init; }
    public string? Subject { get; init; }
    public string? Preview { get; set; }
    public AccountEntity? Account { get; init; }
    public FolderEntity? Folder { get; init; }
    public MessageDetailEntity? Detail { get; init; }
}
