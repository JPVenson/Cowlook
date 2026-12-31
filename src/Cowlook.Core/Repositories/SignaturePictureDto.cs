namespace Cowlook.Core.Repositories;

/// <summary>A picture that signatures and templates of one person show.</summary>
public sealed record SignaturePictureDto(Guid Id, string MediaType, byte[] Content, DateTimeOffset AddedAt);
