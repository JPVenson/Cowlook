namespace Cowlook.Persistence.Entities;

/// <summary>core.dmarc_report.</summary>
internal sealed class DmarcReportEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Domain { get; init; }
    public required string Reporter { get; init; }

    /// <summary>The name the reporter has given it.</summary>
    public required string ReportKey { get; init; }
    public required DateTimeOffset BeginsAt { get; init; }
    public required DateTimeOffset EndsAt { get; init; }
    public required string Policy { get; init; }
    public required int Percent { get; init; }
    public required bool IsTesting { get; init; }
    public required DateTimeOffset ReceivedAt { get; init; }
    public required bool IsVerified { get; init; }
    public AccountEntity? Account { get; init; }
    public List<DmarcRowEntity> Rows { get; init; } = [];
}
