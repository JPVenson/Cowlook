namespace Cowlook.Persistence.Entities;

/// <summary>core.account: one mailbox on one back end.</summary>
internal sealed class AccountEntity
{
    public required Guid Id { get; init; }
    public required Guid PrincipalId { get; init; }
    public required string BackEndId { get; init; }
    public required string BackEndType { get; init; }
    public required string Subject { get; init; }
    public required string Address { get; set; }
    public string? DisplayName { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
}
