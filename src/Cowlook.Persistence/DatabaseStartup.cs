using Cowlook.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cowlook.Persistence;

internal sealed partial class DatabaseStartup(
    CowlookDbContext database, ISingleInstanceLock instanceLock, TimeProvider clock, ILogger<DatabaseStartup> logger)
    : IDatabaseStartup
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    public async Task<bool> PrepareAsync(CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        while (true)
        {
            try
            {
                return await LockAndMigrateAsync(cancellationToken);
            }
            catch (NpgsqlException exception) when (exception.IsTransient && clock.GetElapsedTime(started) < StartupTimeout)
            {
                LogRetry(exception.Message);
                await Task.Delay(RetryDelay, clock, cancellationToken);
            }
            catch (NpgsqlException exception)
            {
                LogUnavailable(exception);
                return false;
            }
        }
    }

    public async Task<(string? Applied, string Newest)> GetSchemaAsync(CancellationToken cancellationToken) =>
        ((await database.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault(), database.Database.GetMigrations().Last());

    public async Task<IReadOnlyList<(string BackEndId, int Accounts)>> ListOtherBackEndsAsync(IReadOnlyCollection<string> backEndIds, CancellationToken cancellationToken) =>
    [
        .. (await database.Accounts.Unscoped("accounts of another back end").Where(row => !backEndIds.Contains(row.BackEndId))
            .GroupBy(row => row.BackEndId).Select(group => new { group.Key, Count = group.Count() }).ToListAsync(cancellationToken)).Select(group => (group.Key, group.Count))
    ];

    private async Task<bool> LockAndMigrateAsync(CancellationToken cancellationToken)
    {
        if (!await instanceLock.HoldAsync(cancellationToken))
        {
            LogSecondInstance();
            return false;
        }

        var known = database.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        var applied = await database.Database.GetAppliedMigrationsAsync(cancellationToken);
        if (applied.FirstOrDefault(migration => !known.Contains(migration)) is { } newer)
        {
            LogSchemaNewer(newer);
            return false;
        }

        await database.Database.MigrateAsync(cancellationToken);
        return true;
    }

    [LoggerMessage(500, LogLevel.Critical, "PRB500 The database is unreachable or refused the connection.")]
    private partial void LogUnavailable(NpgsqlException exception);

    [LoggerMessage(501, LogLevel.Critical, "PRB501 The database schema is newer than this build. Unknown migration: {Migration}.")]
    private partial void LogSchemaNewer(string migration);

    [LoggerMessage(502, LogLevel.Critical, "PRB502 Another cowlook server uses this database.")]
    private partial void LogSecondInstance();

    [LoggerMessage(503, LogLevel.Information, "Waiting for the database: {Reason}")]
    private partial void LogRetry(string reason);
}
