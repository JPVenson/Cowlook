namespace Cowlook.Persistence.Entities;

/// <summary>core.key.</summary>
internal sealed class KeyEntity
{
    public required Guid PrincipalId { get; init; }
    public required Guid Id { get; init; }
    public required string Kind { get; init; }
    public required string Fingerprint { get; init; }
    public required string Name { get; set; }
    public required string[] Addresses { get; set; }
    public required string Algorithm { get; set; }
    public string? Issuer { get; set; }
    public required DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public required byte[] PublicData { get; set; }
    public required long[] KeyIds { get; set; }

    /// <summary>Encrypted with the passphrase of the person, then with the key ring of the server.</summary>
    public byte[]? ProtectedSecret { get; set; }
    public bool IsConfirmed { get; set; }
    public required DateTimeOffset AddedAt { get; init; }

    /// <summary>Hash of the part before the @, an @ and the domain, for each address under which everybody finds the key.</summary>
    public string[] PublishedAs { get; set; } = [];
}
