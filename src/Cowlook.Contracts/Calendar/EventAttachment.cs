namespace Cowlook.Contracts;

/// <param name="Link">An external address. Null if the file lies inside the event.</param>
/// <param name="Size">Approximate number of bytes of such a file.</param>
/// <param name="FileId">Of a file inside of the event, to download it.</param>
public sealed record EventAttachment(string? Name, string? MediaType, string? Link, long? Size, string? FileId = null);
