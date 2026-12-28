namespace Cowlook.Persistence.Entities;

/// <summary>core.trusted_sender.</summary>
internal sealed class TrustedSenderEntity
{
    public required Guid PrincipalId { get; init; }

    /// <summary>In lower case.</summary>
    public required string Address { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
