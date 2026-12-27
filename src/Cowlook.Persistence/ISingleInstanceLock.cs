namespace Cowlook.Persistence;

/// <summary>
/// Keeps a second server away from the database. Much of what a server knows is only in its memory, so two of them
/// would contradict each other.
/// </summary>
public interface ISingleInstanceLock
{
    /// <summary>Takes the lock, or takes it again if the connection that held it was lost.</summary>
    /// <returns>False if another server holds it.</returns>
    /// <exception cref="System.Data.Common.DbException">The database cannot be reached.</exception>
    Task<bool> HoldAsync(CancellationToken cancellationToken);
}
