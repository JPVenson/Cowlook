using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class TrustedSenderRepository(CowlookDbContext database) : ITrustedSenderRepository
{
    public async Task<IReadOnlyList<string>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await Of(scope).OrderBy(row => row.Address).Select(row => row.Address).ToArrayAsync(cancellationToken);

    public Task<bool> ContainsAsync(PrincipalScope scope, string address, CancellationToken cancellationToken) =>
        Of(scope).AnyAsync(row => row.Address == address, cancellationToken);

    public async Task PutAsync(PrincipalScope scope, string address, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await ContainsAsync(scope, address, cancellationToken))
        {
            database.TrustedSenders.Add(new TrustedSenderEntity { PrincipalId = scope.PrincipalId.Value, Address = address, CreatedAt = now });
        }
    }

    public Task DeleteAsync(PrincipalScope scope, string address, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Address == address).ExecuteDeleteAsync(cancellationToken);

    public Task DeleteAllAsync(PrincipalScope scope, CancellationToken cancellationToken) => Of(scope).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<TrustedSenderEntity> Of(PrincipalScope scope) =>
        database.TrustedSenders.Where(row => row.PrincipalId == scope.PrincipalId.Value);
}
