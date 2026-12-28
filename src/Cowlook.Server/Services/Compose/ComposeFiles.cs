using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Compose;

/// <summary>Where uploaded files and messages on their way out are kept.</summary>
internal sealed class ComposeFiles(StorageOptions storage)
{
    /// <summary>One directory for each account, one file for each upload.</summary>
    public string FilesPath { get; } = Path.Combine(storage.DataDirectory, "files");

    /// <summary>Messages on their way out, named after their operation.</summary>
    public string SpoolPath { get; } = Path.Combine(storage.DataDirectory, "spool");

    public string PathOfAttachment(AccountId account, Guid id) => Path.Combine(FilesPath, account.Value.ToString("N"), id.ToString("N"));

    public string PathOfMessage(Guid operation) => Path.Combine(SpoolPath, $"{operation:N}.eml");

    public static FileStream Create(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous);
    }

    /// <summary>A file that is gone as soon as it is closed.</summary>
    public FileStream CreateTemporary()
    {
        Directory.CreateDirectory(SpoolPath);
        return new(Path.Combine(SpoolPath, $"{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    }

    /// <summary>Removes the uploads of an account that is gone.</summary>
    public void Forget(AccountId account)
    {
        try
        {
            Directory.Delete(Path.Combine(FilesPath, account.Value.ToString("N")), recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // There are none, or somebody still reads one. The clean-up looks again.
        }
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
