namespace Cowlook.Persistence.Entities;

/// <summary>audit.event. It has no foreign keys, because it outlives what it tells about.</summary>
internal sealed class AuditEventEntity
{
    public long Id { get; init; }
    public required DateTimeOffset At { get; init; }
    public required string Name { get; init; }
    public string? Reason { get; init; }
    public Guid? PrincipalId { get; init; }
    public Guid? AccountId { get; init; }
    public Guid? SessionId { get; init; }
    public string? ClientAddress { get; init; }
    public string? UserAgent { get; init; }
    public string? TraceId { get; init; }

    public string? Detail { get; init; }
}
