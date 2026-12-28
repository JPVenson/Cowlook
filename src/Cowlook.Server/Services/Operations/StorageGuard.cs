using Cowlook.Core.Configuration;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Watches the disk cowlook usually shares with the mail server (D-116). A full disk would stop the mail of everybody, so the
/// cache gives way long before.
/// </summary>
internal sealed partial class StorageGuard(StorageOptions storage, IDiskSpace disk, TimeProvider clock, ILogger<StorageGuard> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    // The root file system of a container shows the disk that also holds the volume of the database.
    private readonly string[] _directories = [storage.RootDirectory, "/"];
    private readonly Lock _gate = new();
    private bool _isUnreadable;

    /// <summary>As it was found last.</summary>
    public StorageLevel Level { get; private set; }

    public long FreeBytes { get; private set; } = long.MaxValue;

    public long MinFreeSpace => storage.MinFreeSpace;

    /// <summary>How much has to go before everything resumes. Zero as long as nothing is wrong.</summary>
    public long MissingBytes => Level == StorageLevel.Normal ? 0 : Math.Max(0, Above(storage.MinFreeSpace) - FreeBytes);

    /// <summary>Looks now. Whoever is about to write much asks here first.</summary>
    public StorageLevel Check()
    {
        lock (_gate)
        {
            try
            {
                FreeBytes = _directories.Min(disk.GetFreeBytes);
                _isUnreadable = false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // What was known last is a better guess than any other.
                if (!_isUnreadable)
                {
                    _isUnreadable = true;
                    LogUnreadable(exception.Message);
                }

                return Level;
            }

            var (floor, half) = (storage.MinFreeSpace, storage.MinFreeSpace / 2);
            var level = FreeBytes < half || (Level == StorageLevel.Critical && FreeBytes < Above(half)) ? StorageLevel.Critical
                : FreeBytes < floor || (Level != StorageLevel.Normal && FreeBytes < Above(floor)) ? StorageLevel.Low
                : StorageLevel.Normal;
            if (level != Level)
            {
                var free = FreeBytes >> 20;
                switch (level)
                {
                    case StorageLevel.Normal: LogRecovered(free); break;
                    case StorageLevel.Low: LogLow(free, floor >> 20); break;
                    default: LogCritical(free, half >> 20); break;
                }

                Level = level;
            }

            return level;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            Check();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>A little more than the limit, so that nothing switches back and forth at it.</summary>
    private static long Above(long limit) => limit + (limit / 10);

    [LoggerMessage(900, LogLevel.Warning, "Only {FreeMiB} MiB are free on the disk, and there should be {FloorMiB}. Mail works, but nothing more is cached and old cached mail is removed.",
        EventName = "DiskSpaceLow")]
    private partial void LogLow(long freeMiB, long floorMiB);

    [LoggerMessage(901, LogLevel.Error, "Only {FreeMiB} MiB are free on the disk, less than {HalfMiB}. Mail without attachments still works, but uploads are refused now as well.",
        EventName = "DiskSpaceCritical")]
    private partial void LogCritical(long freeMiB, long halfMiB);

    [LoggerMessage(902, LogLevel.Information, "{FreeMiB} MiB are free on the disk again. Caching resumes.", EventName = "DiskSpaceRecovered")]
    private partial void LogRecovered(long freeMiB);

    [LoggerMessage(903, LogLevel.Warning, "The free space of the disk cannot be read: {Reason}")]
    private partial void LogUnreadable(string reason);
}
