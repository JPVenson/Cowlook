namespace Cowlook.Core.Errors;

/// <summary>A folder is gone at the server, or its messages have new numbers.</summary>
public sealed class FolderChangedException(string path, Exception? inner = null) : Exception("The folder is not as it was known.", inner)
{
    public string Path { get; } = path;
}
