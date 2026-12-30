namespace Cowlook.Persistence.Entities;

/// <summary>core.clean_up.</summary>
internal sealed class CleanUpEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid FolderId { get; init; }
    public required string Kind { get; init; }
    public string? Sender { get; init; }
    public required int Days { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastRunAt { get; set; }
    public int Removed { get; set; }
    public AccountEntity? Account { get; init; }
}
