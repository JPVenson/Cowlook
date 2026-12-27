using System.Data.Common;
using Cowlook.Persistence;
using Cowlook.Server.Configuration;

namespace Cowlook.Server.Services;

/// <summary>
/// Keeps the single-instance lock for the life of the process. A restart of the database releases it, so it is taken
/// again. If another server was faster, this one stops.
/// </summary>
internal sealed partial class SingleInstanceGuard(
    ISingleInstanceLock instanceLock, IHostApplicationLifetime application, TimeProvider clock, ILogger<SingleInstanceGuard> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                if (!await instanceLock.HoldAsync(stoppingToken))
                {
                    LogReplaced();
                    Environment.ExitCode = ExitCodes.Unavailable;
                    application.StopApplication();
                    return;
                }
            }
            catch (DbException exception)
            {
                // An outage of the database does not end the process. The next round tries again.
                LogUnavailable(exception.Message);
            }
        }
    }

    [LoggerMessage(510, LogLevel.Critical, "PRB502 Another cowlook server took over this database. This one stops.")]
    private partial void LogReplaced();

    [LoggerMessage(511, LogLevel.Warning, "The database is unavailable: {Reason}")]
    private partial void LogUnavailable(string reason);
}
