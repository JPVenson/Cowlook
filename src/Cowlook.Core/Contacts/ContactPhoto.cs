namespace Cowlook.Core.Contacts;

/// <summary>Where the picture of a contact is. The bytes are read only when somebody looks at them.</summary>
/// <param name="Uri">An external address. The server never fetches it. Null for inline data.</param>
/// <param name="InlineLength">Approximate number of bytes of inline data.</param>
public sealed record ContactPhoto(string? Uri, string? MediaType, long? InlineLength);
