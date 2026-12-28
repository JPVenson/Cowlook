using Cowlook.Core.Errors;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cowlook.Persistence.Repositories;

internal sealed class UnitOfWork(CowlookDbContext database, ILoggerFactory loggers) : IUnitOfWork
{
    /// <summary>Lines of the audit log that are stored but not yet committed.</summary>
    private readonly List<AuditEventEntity> _audited = [];

    public async Task<IUnitOfWorkTransaction> BeginAsync(CancellationToken cancellationToken) =>
        new Transaction(this, database, database.Database.CurrentTransaction is null
            ? await database.Database.BeginTransactionAsync(cancellationToken)
            : null);

    /// <summary>Whoever can write to the database can change the audit log, but not what has already left with the log of the process.</summary>
    private void MirrorAudit()
    {
        var logger = loggers.CreateLogger(AuditMirror.Category);
        foreach (var line in _audited)
        {
            AuditMirror.Write(logger, line);
        }

        _audited.Clear();
    }

    /// <param name="transaction">Null inside of another unit of work. Then the outer one decides.</param>
    private sealed class Transaction(UnitOfWork owner, CowlookDbContext database, IDbContextTransaction? transaction) : IUnitOfWorkTransaction
    {
        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            try
            {
                var audited = database.ChangeTracker.Entries<AuditEventEntity>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity).ToArray();
                await database.SaveChangesAsync(cancellationToken);
                owner._audited.AddRange(audited);
                if (transaction is not null)
                {
                    await transaction.CommitAsync(cancellationToken);
                    owner.MirrorAudit();
                }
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
            if (transaction is not null)
            {
                owner._audited.Clear();
                await transaction.DisposeAsync();
            }
        }
    }
}
