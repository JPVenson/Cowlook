namespace Cowlook.Persistence.Entities;

/// <summary>core.snooze.</summary>
internal sealed class SnoozeEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string InternetMessageId { get; init; }
    public required string ReturnPath { get; init; }
    public required DateTimeOffset Until { get; init; }
    public AccountEntity? Account { get; init; }
}
