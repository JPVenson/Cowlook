namespace Cowlook.Client.Core.Services;

/// <summary>A file on its way to the server.</summary>
/// <param name="Key">By which the browser knows the file.</param>
/// <param name="Progress">From 0 to 100.</param>
/// <param name="Problem">A code of the problem that ended it, or null.</param>
public sealed record UploadItem(int Key, string Name, long Size, bool IsInline, int Progress = 0, string? Problem = null);
