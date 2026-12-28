using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class GroupwareAccountRepository(CowlookDbContext database) : IGroupwareAccountRepository
{
    public Task<GroupwareAccountDto?> FindAsync(AccountScope scope, CancellationToken cancellationToken) =>
        Of(scope).Select(row => new GroupwareAccountDto(
            row.UserAddresses, row.OrganizerAddress, row.OrganizerMail, row.Replies, row.CanCreateCalendars)).SingleOrDefaultAsync(cancellationToken);

    public async Task PutAsync(AccountScope scope, GroupwareAccountDto account, CancellationToken cancellationToken)
    {
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            if (!await database.Accounts.AnyAsync(row => row.Id == scope.AccountId.Value && row.PrincipalId == scope.PrincipalId.Value, cancellationToken))
            {
                throw new ResourceNotFoundException("account");
            }

            database.GroupwareAccounts.Add(row = new() { AccountId = scope.AccountId.Value });
        }

        (row.UserAddresses, row.OrganizerAddress) = ([.. account.UserAddresses], account.OrganizerAddress);
        (row.OrganizerMail, row.Replies, row.CanCreateCalendars) = (account.OrganizerMail, account.Replies, account.CanCreateCalendars);
        await database.SaveChangesAsync(cancellationToken);
    }

    private IQueryable<GroupwareAccountEntity> Of(AccountScope scope) =>
        database.GroupwareAccounts.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
