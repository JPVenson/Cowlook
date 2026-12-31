namespace Cowlook.Persistence.Entities;

/// <summary>core.identity.</summary>
internal sealed class IdentityEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Address { get; init; }
    public string? DisplayName { get; set; }
    public string? ReplyTo { get; set; }
    public required string Origin { get; set; }
    public bool IsDefault { get; set; }
    public Guid? SignatureForNew { get; set; }
    public Guid? SignatureForReply { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public Guid? SentFolder { get; set; }
    public bool IsHidden { get; set; }
    public string? Verification { get; set; }
    public AccountEntity? Account { get; init; }
}
