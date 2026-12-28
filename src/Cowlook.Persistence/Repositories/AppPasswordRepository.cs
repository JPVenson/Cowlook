using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class AppPasswordRepository(CowlookDbContext database) : IAppPasswordRepository
{
    private static readonly Expression<Func<AppPasswordEntity, AppPasswordDto>> ToDto = row => new AppPasswordDto(
        row.GrantId, new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)),
        row.ProtectedSecret, row.CreatedAt, row.IsWithdrawn);

    public async Task<IReadOnlyList<AppPasswordDto>> ListHeldAsync(CancellationToken cancellationToken) =>
        await database.AppPasswords.Unscoped("which grants the server holds").Select(ToDto).ToArrayAsync(cancellationToken);

    public Task<AppPasswordDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken) =>
        Of(scope).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public void Add(AppPasswordDto password) => database.AppPasswords.Add(new AppPasswordEntity
    {
        GrantId = password.GrantId,
        AccountId = password.Account.AccountId.Value,
        ProtectedSecret = password.ProtectedSecret,
        CreatedAt = password.CreatedAt,
        IsWithdrawn = password.IsWithdrawn
    });

    public async Task<bool> DeleteAsync(AccountScope scope, string grantId, CancellationToken cancellationToken) =>
        await Of(scope).Where(row => row.GrantId == grantId).ExecuteDeleteAsync(cancellationToken) != 0;

    public Task WithdrawAsync(PrincipalScope scope, bool atOnce, CancellationToken cancellationToken)
    {
        byte[] nothing = [];
        return database.AppPasswords.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.IsWithdrawn, true).SetProperty(row => row.ProtectedSecret, row => atOnce ? nothing : row.ProtectedSecret), cancellationToken);
    }

    private IQueryable<AppPasswordEntity> Of(AccountScope scope) => database.AppPasswords.Where(row =>
        row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
