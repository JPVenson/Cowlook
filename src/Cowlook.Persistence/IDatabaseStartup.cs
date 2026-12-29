namespace Cowlook.Persistence;

public interface IDatabaseStartup
{
    /// <summary>
    /// Waits up to a minute for the database, makes sure that no other server uses it and brings its schema up to date.
    /// </summary>
    /// <returns>False if the server must not start. The reason has been logged.</returns>
    Task<bool> PrepareAsync(CancellationToken cancellationToken);

    /// <summary>Names the last migration the database has, or null, and the last one this build knows.</summary>
    /// <exception cref="System.Data.Common.DbException">The database cannot be reached.</exception>
    Task<(string? Applied, string Newest)> GetSchemaAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Back ends of accounts that are not the one the configuration names, with the number of accounts. Somebody has given it another id,
    /// and everybody would begin anew. It needs the current schema.
    /// </summary>
    Task<IReadOnlyList<(string BackEndId, int Accounts)>> ListOtherBackEndsAsync(IReadOnlyCollection<string> backEndIds, CancellationToken cancellationToken);
}
