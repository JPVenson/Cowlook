using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Raw messages somebody has opened, one file each. A message never changes and keeps its id, so a file is never out of date.
/// It goes when nobody has opened it for a while, or when space is needed.
/// </summary>
internal sealed partial class MessageCache(StorageOptions storage, RetentionOptions retention, TimeProvider clock, ILogger<MessageCache> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private readonly string _root = Path.Combine(storage.RootDirectory, "cache", "messages");

    /// <summary>Opens the message, fetching it first if it is not here.</summary>
    /// <param name="fetch">Writes the message into the stream it gets.</param>
    public async Task<FileStream> OpenAsync(AccountId account, MessageId message, Func<Stream, Task> fetch)
    {
        var path = Path.Combine(_root, account.Value.ToString("N"), $"{message.Value:N}.eml");
        if (TryOpen(path) is { } cached)
        {
            // The time of the last use decides who goes first. File systems do not note it reliably by themselves.
            File.SetLastWriteTimeUtc(path, clock.GetUtcNow().UtcDateTime);
            return cached;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var staging = $"{path}.{Guid.NewGuid():N}";
        try
        {
            await using (var target = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await fetch(target);
            }

            File.Move(staging, path, overwrite: true);
        }
        catch
        {
            File.Delete(staging);
            throw;
        }

        return TryOpen(path) ?? throw new IOException("The message disappeared from the cache.");
    }

    public void Sweep()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        var oldest = clock.GetUtcNow().UtcDateTime - retention.BodyIdleExpiry;
        var files = new DirectoryInfo(_root).EnumerateFiles("*", SearchOption.AllDirectories).OrderByDescending(file => file.LastWriteTimeUtc).ToArray();
        long total = 0;
        foreach (var file in files)
        {
            total += file.Length;
            if (file.LastWriteTimeUtc < oldest || total > storage.BlobQuota)
            {
                file.Delete();
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                Sweep();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                LogFailure(exception.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static FileStream? TryOpen(string path)
    {
        try
        {
            return new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    [LoggerMessage(740, LogLevel.Warning, "Old messages could not be removed from the cache: {Reason}")]
    private partial void LogFailure(string reason);
}
