namespace Cowlook.Persistence.Entities;

/// <summary>core.send_operation: the outbox.</summary>
internal sealed class SendOperationEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required Guid DraftId { get; init; }
    public required string State { get; set; }
    public string? Stage { get; set; }
    public required string FromAddress { get; init; }
    public required string Subject { get; init; }
    public required string[] Recipients { get; init; }
    public required string InternetMessageId { get; init; }
    public required DateTimeOffset NotBefore { get; set; }
    public required DateTimeOffset Deadline { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? DataStartedAt { get; set; }
    public string? BccHeader { get; set; }
    public string? Problem { get; set; }
    public string? Detail { get; set; }
    public string[] Warnings { get; set; } = [];
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? FinishedAt { get; set; }
    public Guid? PartOf { get; init; }
    public AccountEntity? Account { get; init; }
}
