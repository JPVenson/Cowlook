namespace Cowlook.Contracts;

/// <param name="Link">An external address. Null if the file lies inside the event, where it can only be named.</param>
/// <param name="Size">Approximate number of bytes of such a file.</param>
public sealed record EventAttachment(string? Name, string? MediaType, string? Link, long? Size);
