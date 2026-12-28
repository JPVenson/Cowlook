namespace Cowlook.Client.Core.Services;

/// <summary>A file on the computer of the person, or one that came with a message.</summary>
/// <param name="ReadAsync">Reads all of it when it is needed. Null if the browser cannot, for example because it is a folder or is gone.</param>
public sealed record LocalFile(string Name, long Size, Func<CancellationToken, Task<byte[]?>> ReadAsync);
