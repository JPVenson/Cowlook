using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class SnoozeRepository(CowlookDbContext database) : ISnoozeRepository
{
    public async Task PutAsync(SnoozeDto snooze, CancellationToken cancellationToken)
    {
        await Of(snooze.Account).Where(row => row.InternetMessageId == snooze.InternetMessageId).ExecuteDeleteAsync(cancellationToken);
        database.Snoozes.Add(new SnoozeEntity
        {
            AccountId = snooze.Account.AccountId.Value,
            Id = snooze.Id,
            InternetMessageId = snooze.InternetMessageId,
            ReturnPath = snooze.ReturnPath,
            Until = snooze.Until
        });
    }

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<SnoozeDto>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await database.Snoozes.Unscoped("what comes back from a snooze").Where(row => row.Until <= now).OrderBy(row => row.Until)
            .Select(row => new SnoozeDto(row.Id, new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)), row.InternetMessageId, row.ReturnPath, row.Until))
            .ToArrayAsync(cancellationToken);

    private IQueryable<SnoozeEntity> Of(AccountScope scope) =>
        database.Snoozes.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
