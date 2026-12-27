using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cowlook.Persistence;

internal sealed partial class DatabaseMigrator(CowlookDbContext database, TimeProvider clock, ILogger<DatabaseMigrator> logger)
    : IDatabaseMigrator
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

    public async Task<bool> MigrateAsync(CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        while (true)
        {
            try
            {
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

    [LoggerMessage(500, LogLevel.Critical, "PRB500 The database is unreachable or refused the connection.")]
    private partial void LogUnavailable(NpgsqlException exception);

    [LoggerMessage(501, LogLevel.Critical, "PRB501 The database schema is newer than this build. Unknown migration: {Migration}.")]
    private partial void LogSchemaNewer(string migration);

    [LoggerMessage(502, LogLevel.Information, "Waiting for the database: {Reason}")]
    private partial void LogRetry(string reason);
}
