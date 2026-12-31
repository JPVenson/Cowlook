namespace Cowlook.Persistence.Entities;

/// <summary>core.signature_picture.</summary>
internal sealed class SignaturePictureEntity
{
    public required Guid PrincipalId { get; init; }
    public required Guid Id { get; init; }
    public required string MediaType { get; init; }
    public required byte[] Content { get; init; }
    public required DateTimeOffset AddedAt { get; init; }
}
