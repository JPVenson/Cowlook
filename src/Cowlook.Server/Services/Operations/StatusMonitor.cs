using System.Data.Common;
using Cowlook.Core.Repositories;

namespace Cowlook.Server.Services.Operations;

/// <summary>
/// Looks every minute whether everything works, so that the public status costs nothing, and writes the numbers to the log
/// every five minutes (architecture/12, sections 7.3 and 7.4).
/// </summary>
internal sealed partial class StatusMonitor(
    StatusReader reader, IServiceScopeFactory scopes, IHostApplicationLifetime application, TimeProvider clock, ILogger<StatusMonitor> logger) : BackgroundService
{
    private const int RoundsPerLine = 5;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    /// <summary>What everybody may know: <c>ok</c> or <c>degraded</c>.</summary>
    public string State { get; private set; } = SystemStatus.Ok;

    /// <summary>
    /// Whether requests can be answered: <c>ready</c>, <c>degraded</c> or <c>not-ready</c>. Degraded is good enough to go on,
    /// because what is known can still be read.
    /// </summary>
    public async Task<string> ReadReadinessAsync(CancellationToken cancellationToken)
    {
        if (!application.ApplicationStarted.IsCancellationRequested || application.ApplicationStopping.IsCancellationRequested)
        {
            return "not-ready";
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IRetentionRepository>().HasAccountsAsync(cancellationToken);
            return State == SystemStatus.Ok ? "ready" : SystemStatus.Degraded;
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException { InnerException: DbException })
        {
            return "not-ready";
        }
    }

    /// <summary>One round.</summary>
    /// <param name="writesNumbers">Whether the numbers go to the log.</param>
    public async Task LookAsync(bool writesNumbers, CancellationToken cancellationToken)
    {
        var status = await reader.ReadAsync(isThorough: false, cancellationToken);
        State = status.State;

        // The log says once what is wrong, and once that it is over.
        foreach (var check in status.Checks.Where(check => !check.IsHealthy && _reported.Add(check.Name)))
        {
            LogProblem(check.Name, check.Detail);
        }

        foreach (var check in status.Checks.Where(check => check.IsHealthy && _reported.Remove(check.Name)))
        {
            LogOver(check.Name, check.Detail);
        }

        if (writesNumbers && status.Numbers is { } numbers)
        {
            LogNumbers(status.State, numbers.People, numbers.Sessions, numbers.Grants, numbers.Streams, numbers.Accounts, numbers.FailingAccounts,
                numbers.Connections, numbers.ConnectionLimit, numbers.WaitingSends, numbers.UndecidedSends, numbers.DatabaseBytes >> 20, numbers.FreeBytes >> 20, numbers.BackupAgeHours);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        for (var round = 1; await timer.WaitForNextTickAsync(stoppingToken); round++)
        {
            try
            {
                await LookAsync(round % RoundsPerLine == 0, stoppingToken);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException && !stoppingToken.IsCancellationRequested)
            {
                // Whoever only looks must not be the one that stops the server.
                State = SystemStatus.Degraded;
                LogUnexpected(exception);
            }
        }
    }

    [LoggerMessage(940, LogLevel.Information,
        "{State}: {People} people, {Sessions} sessions, {Grants} grants, {Streams} streams, {Accounts} mailboxes in use ({FailingAccounts} failing) "
        + "with {Connections} of {ConnectionLimit} connections, {WaitingSends} messages waiting ({UndecidedSends} undecided), database {DatabaseMiB} MiB, {FreeMiB} MiB free, backup {BackupAgeHours} hours old.",
        EventName = "StatusSummary")]
    private partial void LogNumbers(string state, int people, int sessions, int grants, int streams, int accounts, int failingAccounts,
        int connections, int connectionLimit, int waitingSends, int undecidedSends, long databaseMiB, long freeMiB, double? backupAgeHours);

    [LoggerMessage(943, LogLevel.Error, "The state of the server could not be read.")]
    private partial void LogUnexpected(Exception exception);

    [LoggerMessage(941, LogLevel.Warning, "Not in order: {Check}, {Detail}.", EventName = "CheckFailed")]
    private partial void LogProblem(string check, string detail);

    [LoggerMessage(942, LogLevel.Information, "In order again: {Check}, {Detail}.", EventName = "CheckRecovered")]
    private partial void LogOver(string check, string detail);
}
