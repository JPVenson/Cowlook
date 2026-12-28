namespace Cowlook.Core.Rendering;

/// <summary>One body part after its transfer encoding was removed.</summary>
/// <param name="Charset">As declared by the sender. It may be missing, unknown or wrong.</param>
/// <param name="DelSp">The delsp parameter of flowed text.</param>
public sealed record BodyPart(ReadOnlyMemory<byte> Content, BodyKind Kind, string? Charset = null, bool DelSp = false);
