using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Core.Rules;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class RuleVersionRepository(CowlookDbContext database) : IRuleVersionRepository
{
    public async Task<RuleVersionDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken) =>
        await Of(scope).AsNoTracking().SingleOrDefaultAsync(cancellationToken) is { } row
            ? new(row.WrittenRevision,
                row.Written is null ? null : new StoredScript(row.Written, WrittenByCowlook: true),
                row.Previous is null ? null : new StoredScript(row.Previous, row.IsPreviousGenuine),
                row.RedirectTargets)
            : null;

    public async Task PutAsync(AccountScope scope, RuleVersionDto version, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            if (!await database.Accounts.AnyAsync(
                account => account.Id == scope.AccountId.Value && account.PrincipalId == scope.PrincipalId.Value, cancellationToken))
            {
                throw new ResourceNotFoundException("account");
            }

            database.RuleVersions.Add(row = new() { AccountId = scope.AccountId.Value, UpdatedAt = now });
        }

        (row.WrittenRevision, row.Written) = (version.WrittenRevision, version.Written?.Content.ToArray());
        (row.Previous, row.IsPreviousGenuine) = (version.Previous?.Content.ToArray(), version.Previous?.WrittenByCowlook ?? false);
        (row.RedirectTargets, row.UpdatedAt) = ([.. version.RedirectTargets], now);
    }

    private IQueryable<RuleVersionEntity> Of(AccountScope scope) => database.RuleVersions.Where(row =>
        row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
