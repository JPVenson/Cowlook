namespace Cowlook.Persistence.Entities;

/// <summary>auth.push_target: a browser that is told about news. It goes with its session.</summary>
internal sealed class PushTargetEntity
{
    public required Guid SessionId { get; init; }
    public required Guid PrincipalId { get; init; }
    public required string Endpoint { get; init; }
    public required byte[] Key { get; init; }
    public required byte[] Secret { get; init; }
    public required string Zone { get; init; }
    public required string Language { get; init; }
    public required bool ShowsDetails { get; init; }
    public SessionEntity? Session { get; init; }
}
