using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Removes files that no row of the store names. They stem from a crash between the two, from people who were removed, and from
/// drafts that ended somewhere else. The disk is listed first and the store is asked afterwards, so nothing new looks forgotten.
/// </summary>
internal sealed partial class FileSweeper(IServiceScopeFactory scopes, MessageCache cache, ComposeFiles files, TimeProvider clock, ILogger<FileSweeper> logger)
{
    private const int BatchSize = 1000;

    /// <summary>A file that is written before its row needs this long at most.</summary>
    private static readonly TimeSpan GraceOfUploads = TimeSpan.FromDays(1);

    private static readonly TimeSpan GraceOfMessages = TimeSpan.FromHours(1);

    /// <returns>How many files were removed.</returns>
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IRetentionRepository>();
        var cached = ListDirectories(cache.DirectoryPath);
        var uploaded = ListDirectories(files.FilesPath);
        var outgoing = ListFiles(files.SpoolPath);
        if (!await store.HasAccountsAsync(cancellationToken))
        {
            // Most likely this is the wrong database, or one that waits for its backup. The files may be all that is left.
            if (uploaded.Count != 0 || outgoing.Length != 0)
            {
                LogEmptyStore();
            }

            return 0;
        }

        var removed = await SweepDirectoriesAsync(store, cached, GraceOfMessages, ".eml", store.FindMessagesAsync, cancellationToken)
            + await SweepDirectoriesAsync(store, uploaded, GraceOfUploads, "", store.FindAttachmentsAsync, cancellationToken)
            + await SweepFilesAsync(outgoing, GraceOfMessages, ".eml", store.FindOperationsAsync, cancellationToken);
        if (removed != 0)
        {
            LogRemoved(removed);
        }

        return removed;
    }

    private async Task<int> SweepDirectoriesAsync(IRetentionRepository store, Dictionary<AccountId, DirectoryInfo> directories, TimeSpan grace, string extension,
        Func<AccountId, IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlySet<Guid>>> find, CancellationToken cancellationToken)
    {
        var removed = 0;
        var known = await store.FindAccountsAsync(directories.Keys, cancellationToken);
        foreach (var (account, directory) in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = ListFiles(directory.FullName);
            if (!known.Contains(account))
            {
                removed += content.Length;
                TryDelete(() => directory.Delete(recursive: true));
                continue;
            }

            removed += await SweepFilesAsync(content, grace, extension, (ids, token) => find(account, ids, token), cancellationToken);
        }

        return removed;
    }

    private async Task<int> SweepFilesAsync(FileInfo[] content, TimeSpan grace, string extension,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlySet<Guid>>> find, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var removed = 0;
        foreach (var batch in content.Where(file => now - file.LastWriteTimeUtc > grace).Chunk(BatchSize))
        {
            var ids = batch.ToDictionary(file => file, file => TryParse(file.Name, extension));
            var known = await find([.. ids.Values.OfType<Guid>()], cancellationToken);
            foreach (var (file, id) in ids)
            {
                // A name that is no id is a file somebody was writing when the process ended.
                if (id is { } value ? !known.Contains(value) : now - file.LastWriteTimeUtc > GraceOfUploads)
                {
                    removed += TryDelete(file.Delete) ? 1 : 0;
                }
            }
        }

        return removed;
    }

    private static Guid? TryParse(string name, string extension) => name.EndsWith(extension, StringComparison.Ordinal)
        && Guid.TryParseExact(name.AsSpan(0, name.Length - extension.Length), "N", out var id) ? id : null;

    /// <summary>Directories whose name is the id of an account. Nothing else belongs to cowlook.</summary>
    private static Dictionary<AccountId, DirectoryInfo> ListDirectories(string path) => !Directory.Exists(path) ? []
        : new DirectoryInfo(path).EnumerateDirectories().Where(directory => Guid.TryParseExact(directory.Name, "N", out _))
            .ToDictionary(directory => new AccountId(Guid.ParseExact(directory.Name, "N")));

    private static FileInfo[] ListFiles(string path)
    {
        try
        {
            return [.. new DirectoryInfo(path).EnumerateFiles()];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    private bool TryDelete(Action delete)
    {
        try
        {
            delete();
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailure(exception.Message);
            return false;
        }
    }

    [LoggerMessage(920, LogLevel.Information, "{Files} files that belong to nobody were removed.", EventName = "OrphanedFilesRemoved")]
    private partial void LogRemoved(int files);

    [LoggerMessage(921, LogLevel.Warning, "The database knows nobody, but there are uploaded files. They are kept. Is this the right database?")]
    private partial void LogEmptyStore();

    [LoggerMessage(922, LogLevel.Warning, "A file that belongs to nobody could not be removed: {Reason}")]
    private partial void LogFailure(string reason);
}
