using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Server.Services.Operations;

namespace Cowlook.Server.Services.Mail;

/// <summary>
/// Raw messages somebody has opened, one file each. A message never changes and keeps its id, so a file is never out of date.
/// It goes when nobody has opened it for a while, or when space is needed.
/// </summary>
internal sealed partial class MessageCache(
    StorageOptions storage, RetentionOptions retention, StorageGuard guard, TimeProvider clock, ILogger<MessageCache> logger) : BackgroundService
{
    private static readonly TimeSpan Round = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>One directory for each account, one file for each message.</summary>
    public string DirectoryPath { get; } = Path.Combine(storage.RootDirectory, "cache", "messages");

    /// <summary>Opens the message, fetching it first if it is not here. On a full disk it is fetched each time and not kept.</summary>
    /// <param name="fetch">Writes the message into the stream it gets.</param>
    public async Task<FileStream> OpenAsync(AccountId account, MessageId message, Func<Stream, Task> fetch)
    {
        var path = Path.Combine(DirectoryPath, account.Value.ToString("N"), $"{message.Value:N}.eml");
        if (TryOpen(path) is { } cached)
        {
            // The time of the last use decides who goes first. File systems do not note it reliably by themselves.
            File.SetLastWriteTimeUtc(path, clock.GetUtcNow().UtcDateTime);
            return cached;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (guard.Check() != StorageLevel.Normal)
        {
            return await PassThroughAsync($"{path}.{Guid.NewGuid():N}", fetch);
        }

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

    /// <summary>Removes every message of an account.</summary>
    public void Forget(AccountId account)
    {
        try
        {
            Directory.Delete(Path.Combine(DirectoryPath, account.Value.ToString("N")), recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nobody has opened a message.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogFailure(exception.Message);
        }
    }

    /// <summary>Removes what nobody has opened for long, and more if the quota or the disk needs it, the longest unused first.</summary>
    public void Sweep()
    {
        if (!Directory.Exists(DirectoryPath))
        {
            return;
        }

        var oldest = clock.GetUtcNow().UtcDateTime - retention.BodyIdleExpiry;
        var files = new DirectoryInfo(DirectoryPath).EnumerateFiles("*", SearchOption.AllDirectories).OrderByDescending(file => file.LastWriteTimeUtc).ToArray();
        var allowed = Math.Min(storage.BlobQuota, files.Sum(file => file.Length) - guard.MissingBytes);
        long total = 0;
        foreach (var file in files)
        {
            total += file.Length;
            if (file.LastWriteTimeUtc < oldest || total > allowed)
            {
                file.Delete();
            }
        }
    }

    public long CountBytes() => !Directory.Exists(DirectoryPath) ? 0
        : new DirectoryInfo(DirectoryPath).EnumerateFiles("*", SearchOption.AllDirectories).Sum(file => file.Length);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Round, clock);
        var next = clock.GetUtcNow();
        do
        {
            if (clock.GetUtcNow() < next && guard.Level == StorageLevel.Normal)
            {
                continue;
            }

            next = clock.GetUtcNow() + Interval;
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

    /// <summary>The message in a file that is gone as soon as it is closed.</summary>
    private static async Task<FileStream> PassThroughAsync(string path, Func<Stream, Task> fetch)
    {
        var target = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            await fetch(target);
            target.Position = 0;
            return target;
        }
        catch
        {
            await target.DisposeAsync();
            throw;
        }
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
