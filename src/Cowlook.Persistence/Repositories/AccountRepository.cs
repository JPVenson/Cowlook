using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class AccountRepository(CowlookDbContext database) : IAccountRepository
{
    public async Task<IReadOnlyList<AccountDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.Accounts.Where(row => row.PrincipalId == scope.PrincipalId.Value)
            .OrderByDescending(row => row.IsPrimary).ThenBy(row => row.SortOrder).ThenBy(row => row.CreatedAt)
            .Select(row => new AccountDto(new AccountId(row.Id), new PrincipalId(row.PrincipalId), row.BackEndId,
                row.BackEndType, row.Subject, row.Address, row.DisplayName, row.IsPrimary, row.CreatedAt))
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<AccountScope>> ListScopesByBackEndAsync(
        string backEndId, CancellationToken cancellationToken) =>
        await database.Accounts.Unscoped("accounts of a back end at start-up").Where(row => row.BackEndId == backEndId)
            .Select(row => new AccountScope(new PrincipalId(row.PrincipalId), new AccountId(row.Id)))
            .ToArrayAsync(cancellationToken);

    public void Add(AccountDto account) => database.Accounts.Add(new AccountEntity
    {
        Id = account.Id.Value,
        PrincipalId = account.PrincipalId.Value,
        BackEndId = account.BackEndId,
        BackEndType = account.BackEndType,
        Subject = account.Subject,
        Address = account.Address,
        DisplayName = account.DisplayName,
        IsPrimary = account.IsPrimary,
        CreatedAt = account.CreatedAt
    });

    public Task DeleteAsync(AccountScope scope, CancellationToken cancellationToken) =>
        database.Accounts.Where(row => row.Id == scope.AccountId.Value && row.PrincipalId == scope.PrincipalId.Value).ExecuteDeleteAsync(cancellationToken);
}
