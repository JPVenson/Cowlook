using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Compose;

/// <summary>Where uploaded files and messages on their way out are kept.</summary>
internal sealed class ComposeFiles(StorageOptions storage)
{
    private readonly string _files = Path.Combine(storage.RootDirectory, "files");
    private readonly string _spool = Path.Combine(storage.RootDirectory, "spool");

    public string PathOfAttachment(AccountId account, Guid id) => Path.Combine(_files, account.Value.ToString("N"), id.ToString("N"));

    public string PathOfMessage(Guid operation) => Path.Combine(_spool, $"{operation:N}.eml");

    public static FileStream Create(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous);
    }

    /// <summary>A file that is gone as soon as it is closed.</summary>
    public FileStream CreateTemporary()
    {
        Directory.CreateDirectory(_spool);
        return new(Path.Combine(_spool, $"{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    }

    public static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            // Somebody still reads it. The clean-up by age takes it later.
        }
    }
}
