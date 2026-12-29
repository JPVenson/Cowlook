using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class AccountCredentialRepository(CowlookDbContext database) : IAccountCredentialRepository
{
    private static readonly Expression<Func<AccountCredentialEntity, AccountCredentialDto>> ToDto = row => new AccountCredentialDto(
        new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)), row.GrantId, row.ProtectedSecret, row.CreatedAt, row.RefusedAt);

    public async Task<IReadOnlyList<AccountCredentialDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.AccountCredentials.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).Select(ToDto).ToArrayAsync(cancellationToken);

    public Task<AccountCredentialDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken) => Of(scope).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public void Add(AccountCredentialDto credential) => database.AccountCredentials.Add(new()
    {
        AccountId = credential.Account.AccountId.Value,
        GrantId = credential.GrantId,
        ProtectedSecret = credential.ProtectedSecret,
        CreatedAt = credential.CreatedAt,
        RefusedAt = credential.RefusedAt
    });

    public async Task<bool> ReplaceSecretAsync(AccountScope scope, string grantId, byte[] protectedSecret, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.GrantId == grantId).ExecuteUpdateAsync(set => set.SetProperty(row => row.ProtectedSecret, protectedSecret), cancellationToken) != 0;

    public Task DeleteAsync(AccountScope scope, CancellationToken cancellationToken) => Of(scope).ExecuteDeleteAsync(cancellationToken);

    public async Task<bool> NoteRefusedAsync(AccountScope scope, string grantId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.GrantId == grantId && row.RefusedAt == null).ExecuteUpdateAsync(set => set.SetProperty(row => row.RefusedAt, now), cancellationToken) != 0;

    private IQueryable<AccountCredentialEntity> Of(AccountScope scope) =>
        database.AccountCredentials.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
