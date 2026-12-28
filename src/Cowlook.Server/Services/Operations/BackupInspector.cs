using System.Globalization;
using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services.Operations;

/// <summary>Looks how old the newest backup set is. The sets are written by <c>deploy/backup/cowlook-backup</c>; the server only sees them.</summary>
internal sealed class BackupInspector(StorageOptions storage)
{
    /// <summary>The form of the name of a set.</summary>
    public const string NameFormat = "yyyyMMdd'T'HHmmss'Z'";

    private readonly string _directory = Path.Combine(storage.RootDirectory, "backup");

    /// <summary>False if nobody has set up backups, or if the server cannot see them.</summary>
    public bool IsSetUp => Directory.Exists(_directory);

    /// <returns>Null if there is no complete set.</returns>
    public DateTimeOffset? FindNewest()
    {
        try
        {
            // The manifest is written last, so a set without one is not complete.
            return new DirectoryInfo(_directory).EnumerateDirectories().Where(set => File.Exists(Path.Combine(set.FullName, "manifest.json")))
                .Select(set => DateTimeOffset.TryParseExact(set.Name, NameFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time : (DateTimeOffset?)null)
                .Max();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
