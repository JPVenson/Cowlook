using Npgsql;

namespace Cowlook.Persistence;

/// <summary>
/// A PostgreSQL advisory lock on a connection of its own. PostgreSQL releases it with the connection, also after a crash.
/// </summary>
internal sealed class SingleInstanceLock(string connectionString) : ISingleInstanceLock, IAsyncDisposable
{
    // Any constant will do. Advisory locks belong to one database, which cowlook has to itself.
    private const long Key = 0x636f776c6f6f6b;

    private readonly string _connectionString =
        new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, ApplicationName = "cowlook lock" }.ConnectionString;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private NpgsqlConnection? _holder;

    public async Task<bool> HoldAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return (_holder is not null && await IsAliveAsync(_holder, cancellationToken)) || await TakeAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_holder is not null)
        {
            await _holder.DisposeAsync();
        }

        _gate.Dispose();
    }

    private static async Task<bool> IsAliveAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = new NpgsqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException)
        {
            // Broken now, or already closed by an earlier failure. The lock went with it.
            return false;
        }
    }

    private async Task<bool> TakeAsync(CancellationToken cancellationToken)
    {
        if (_holder is not null)
        {
            await _holder.DisposeAsync();
            _holder = null;
        }

        var connection = new NpgsqlConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock($1)", connection)
            {
                Parameters = { new() { Value = Key } }
            };
            if (await command.ExecuteScalarAsync(cancellationToken) is true)
            {
                (_holder, connection) = (connection, null);
                return true;
            }

            return false;
        }
        finally
        {
            if (connection is not null)
            {
                await connection.DisposeAsync();
            }
        }
    }
}
