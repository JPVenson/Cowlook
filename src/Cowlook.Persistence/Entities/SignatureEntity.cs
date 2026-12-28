namespace Cowlook.Persistence.Entities;

/// <summary>core.signature.</summary>
internal sealed class SignatureEntity
{
    public required Guid AccountId { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; set; }
    public required string Html { get; set; }

    /// <summary>A text to insert while writing, and no signature.</summary>
    public bool IsTemplate { get; set; }
    public AccountEntity? Account { get; init; }
}
