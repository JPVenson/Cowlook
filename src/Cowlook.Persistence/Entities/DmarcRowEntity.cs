using System.Net;

namespace Cowlook.Persistence.Entities;

/// <summary>core.dmarc_row.</summary>
internal sealed class DmarcRowEntity
{
    public required Guid AccountId { get; init; }
    public required Guid ReportId { get; init; }
    public required int Number { get; init; }
    public required IPAddress Source { get; init; }
    public required long Count { get; init; }
    public required string Disposition { get; init; }
    public required bool IsDkimAligned { get; init; }
    public required bool IsSpfAligned { get; init; }
    public required string HeaderFrom { get; init; }
    public string? DkimDomain { get; init; }
    public string? DkimSelector { get; init; }
    public required string DkimResult { get; init; }
    public string? SpfDomain { get; init; }
    public required string SpfResult { get; init; }
    public string? OverrideReason { get; init; }
    public DmarcReportEntity? Report { get; init; }
}
