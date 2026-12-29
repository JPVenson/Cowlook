namespace Cowlook.Persistence.Entities;

/// <summary>auth.pending_authorization: a sign-in that is under way at mailcow or another provider.</summary>
internal sealed class PendingAuthorizationEntity
{
    /// <summary>SHA-256 of the state in the address. The state itself is never stored.</summary>
    public required byte[] StateHash { get; init; }
    public required string BackEndId { get; init; }
    public required string ReturnPath { get; init; }
    public required bool IsSharedComputer { get; init; }
    public required byte[] CorrelationHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public Guid? PrincipalId { get; init; }
    public Guid? AccountId { get; init; }
    public byte[]? ProtectedVerifier { get; init; }
}
