namespace Cowlook.Persistence;

public interface IDatabaseMigrator
{
    /// <summary>Waits up to a minute for the database and brings its schema up to date.</summary>
    /// <returns>False if the server must not start. The reason has been logged.</returns>
    Task<bool> MigrateAsync(CancellationToken cancellationToken);
}
