namespace Cowlook.Client.Core.Services;

/// <summary>Where a file goes, and what the server wants to see with it.</summary>
public sealed record UploadTarget(string Address, IReadOnlyDictionary<string, string> Headers);
