using System.Globalization;
using System.Text;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;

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

    public void DeleteMessages(IEnumerable<SendOperationDto> operations)
    {
        foreach (var operation in operations)
        {
            Delete(PathOfMessage(operation.Id));
        }
    }

    public static FileStream Create(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous);
    }

    /// <summary>Writes a file as a whole. Somebody else may write the same one, or read it already.</summary>
    public static async Task WriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var staging = $"{path}.{Guid.NewGuid():N}";
        try
        {
            await using (var file = Create(staging))
            {
                await file.WriteAsync(content, cancellationToken);
            }

            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            Delete(staging);
        }
    }

    /// <summary>A file that is gone as soon as it is closed.</summary>
    public FileStream CreateTemporary()
    {
        Directory.CreateDirectory(SpoolPath);
        return new(Path.Combine(SpoolPath, $"{Guid.NewGuid():N}.tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    }

    /// <summary>
    /// Writes another date into a message that is ready but leaves at another time than planned. The date stands before what a signature
    /// covers. Does nothing if there is no such file.
    /// </summary>
    public async Task RedateAsync(string path, DateTimeOffset date, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var staging = $"{path}.{Guid.NewGuid():N}";
        try
        {
            var message = await File.ReadAllBytesAsync(path, cancellationToken);
            var header = message.AsSpan(0, Math.Max(message.AsSpan().IndexOf("\r\n\r\n"u8), 0));
            var start = header.StartsWith("Date: "u8) ? 0 : header.IndexOf("\r\nDate: "u8) + 2;
            if (start == 1)
            {
                return;
            }

            var length = message.AsSpan(start).IndexOf("\r\n"u8);
            byte[] changed = [.. message.AsSpan(0, start), .. Encoding.ASCII.GetBytes(date.ToUniversalTime().ToString("'Date: 'ddd, dd MMM yyyy HH:mm:ss '+0000'", CultureInfo.InvariantCulture)), .. message.AsSpan(start + length)];
            await File.WriteAllBytesAsync(staging, changed, cancellationToken);
            File.Move(staging, path, overwrite: true);
        }
        finally
        {
            Delete(staging);
        }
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
