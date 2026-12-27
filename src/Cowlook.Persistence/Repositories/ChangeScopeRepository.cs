using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class ChangeScopeRepository(CowlookDbContext database, DataScope dataScope) : IChangeScopeRepository
{
    public async Task<IReadOnlyList<ChangeScopeDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.ChangeScopes.Where(row => row.PrincipalId == scope.PrincipalId.Value)
            .OrderBy(row => row.AccountId)
            .Select(row => new ChangeScopeDto(
                row.AccountId == null ? null : new AccountId(row.AccountId.Value), row.Generation, row.Changed))
            .ToArrayAsync(cancellationToken);

    public void Add(PrincipalScope scope) => database.ChangeScopes.Add(new ChangeScopeEntity
    {
        ScopeId = scope.PrincipalId.Value,
        PrincipalId = scope.PrincipalId.Value
    });

    public void Add(AccountScope scope) => database.ChangeScopes.Add(new ChangeScopeEntity
    {
        ScopeId = scope.AccountId.Value,
        PrincipalId = scope.PrincipalId.Value,
        AccountId = scope.AccountId.Value
    });

    public Task<long> AdvanceAsync(PrincipalScope scope, string changedType, CancellationToken cancellationToken) =>
        AdvanceAsync(dataScope.Includes(scope), scope.PrincipalId, scope.PrincipalId.Value, changedType, cancellationToken);

    public Task<long> AdvanceAsync(AccountScope scope, string changedType, CancellationToken cancellationToken) =>
        AdvanceAsync(dataScope.Includes(scope), scope.PrincipalId, scope.AccountId.Value, changedType, cancellationToken);

    private async Task<long> AdvanceAsync(
        bool isVisible, PrincipalId owner, Guid scopeId, string changedType, CancellationToken cancellationToken)
    {
        // The owner filters of the context do not reach hand-written SQL.
        if (!isVisible)
        {
            throw new ResourceNotFoundException("change scope");
        }

        if (database.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The counter may only advance inside a transaction, which holds its lock.");
        }

        // One statement takes the lock and returns the new value, so commit order equals counter order.
        var values = await database.Database.SqlQuery<long>($"""
            UPDATE core.change_scope
               SET counter = counter + 1,
                   changed = changed || jsonb_build_object({changedType}::text, counter + 1)
             WHERE scope_id = {scopeId} AND principal_id = {owner.Value}
            RETURNING counter AS "Value"
            """).ToListAsync(cancellationToken);
        return values.Count == 1 ? values[0] : throw new ResourceNotFoundException("change scope");
    }
}
