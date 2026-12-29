using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class PendingAuthorizationRepository(CowlookDbContext database) : IPendingAuthorizationRepository
{
    public void Add(ReadOnlyMemory<byte> stateHash, PendingAuthorizationDto authorization) =>
        database.PendingAuthorizations.Add(new PendingAuthorizationEntity
        {
            StateHash = stateHash.ToArray(),
            BackEndId = authorization.BackEndId,
            ReturnPath = authorization.ReturnPath,
            IsSharedComputer = authorization.IsSharedComputer,
            CorrelationHash = authorization.CorrelationHash.ToArray(),
            ExpiresAt = authorization.ExpiresAt,
            PrincipalId = authorization.PrincipalId,
            AccountId = authorization.AccountId,
            ProtectedVerifier = authorization.ProtectedVerifier
        });

    public async Task<PendingAuthorizationDto?> TakeAsync(ReadOnlyMemory<byte> stateHash, CancellationToken cancellationToken)
    {
        var hash = stateHash.ToArray();
        var rows = await database.PendingAuthorizations
            .FromSql($"DELETE FROM auth.pending_authorization WHERE state_hash = {hash} RETURNING *")
            .AsNoTracking().ToArrayAsync(cancellationToken);
        return rows is [var row]
            ? new(row.BackEndId, row.ReturnPath, row.IsSharedComputer, row.CorrelationHash, row.ExpiresAt, row.PrincipalId, row.AccountId, row.ProtectedVerifier)
            : null;
    }

    public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        database.PendingAuthorizations.Where(row => row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
}
