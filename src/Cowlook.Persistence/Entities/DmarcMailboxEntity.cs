namespace Cowlook.Persistence.Entities;

/// <summary>core.dmarc_mailbox.</summary>
internal sealed class DmarcMailboxEntity
{
    public required Guid AccountId { get; init; }
    public required string Address { get; set; }
    public required string AfterReading { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastRunAt { get; set; }
    public Guid? LastMessageId { get; set; }
    public int Unreadable { get; set; }
    public AccountEntity? Account { get; init; }
}
