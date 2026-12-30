namespace Cowlook.Persistence.Entities;

/// <summary>core.draft: a message somebody is writing.</summary>
internal sealed class DraftEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Mode { get; init; }
    public Guid? SourceId { get; init; }
    public string? InReplyTo { get; init; }
    public string[] References { get; init; } = [];
    public string? FromName { get; set; }
    public required string FromAddress { get; set; }
    public AddressColumn[] To { get; set; } = [];
    public AddressColumn[] Cc { get; set; } = [];
    public AddressColumn[] Bcc { get; set; } = [];
    public AddressColumn[] ReplyTo { get; set; } = [];
    public required string Subject { get; set; }
    public required string Html { get; set; }
    public bool IsPlainText { get; set; }
    public bool RequestsReceipt { get; set; }
    public bool Signs { get; set; }
    public bool Encrypts { get; set; }

    /// <summary>The calendar part of a message that suggests another time for a meeting.</summary>
    public string? Proposal { get; init; }
    public short Importance { get; set; }
    public int Revision { get; set; }
    public Guid? LockedBy { get; set; }
    public string? CopyPath { get; set; }
    public long? CopyUidValidity { get; set; }
    public long? CopyUid { get; set; }
    public int? CopyRevision { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public long UpdatedChange { get; set; }
    public AccountEntity? Account { get; init; }
    public List<DraftAttachmentEntity> Attachments { get; init; } = [];
}
