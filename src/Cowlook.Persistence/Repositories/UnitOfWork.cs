using Cowlook.Core.Errors;
using Cowlook.Core.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cowlook.Persistence.Repositories;

internal sealed class UnitOfWork(CowlookDbContext database) : IUnitOfWork
{
    public async Task<IUnitOfWorkTransaction> BeginAsync(CancellationToken cancellationToken) =>
        new Transaction(database, await database.Database.BeginTransactionAsync(cancellationToken));

    private sealed class Transaction(CowlookDbContext database, IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException exception)
                when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                throw new DuplicateKeyException(exception);
            }
        }

        public async ValueTask DisposeAsync()
        {
            // Also forgets rows that were staged but never committed.
            database.ChangeTracker.Clear();
            await transaction.DisposeAsync();
        }
    }
}
