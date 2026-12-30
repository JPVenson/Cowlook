using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CleanUpRepository(CowlookDbContext database) : ICleanUpRepository
{
    private static readonly Expression<Func<CleanUpEntity, CleanUpDto>> ToDto = row => new CleanUpDto(row.Id, new AccountScope(new PrincipalId(row.Account!.PrincipalId), new AccountId(row.AccountId)),
        new FolderId(row.FolderId), row.Kind, row.Sender, row.Days, row.CreatedAt, row.LastRunAt, row.Removed);

    public async Task<IReadOnlyList<CleanUpDto>> ListAsync(AccountScope scope, CancellationToken cancellationToken) =>
        await Of(scope).OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).Select(ToDto).ToArrayAsync(cancellationToken);

    public async Task PutAsync(CleanUpDto cleanUp, CancellationToken cancellationToken)
    {
        await Of(cleanUp.Account).Where(row => row.FolderId == cleanUp.FolderId.Value && row.Sender == cleanUp.Sender && row.Kind == cleanUp.Kind).ExecuteDeleteAsync(cancellationToken);
        database.CleanUps.Add(new CleanUpEntity
        {
            AccountId = cleanUp.Account.AccountId.Value,
            Id = cleanUp.Id,
            FolderId = cleanUp.FolderId.Value,
            Kind = cleanUp.Kind,
            Sender = cleanUp.Sender,
            Days = cleanUp.Days,
            CreatedAt = cleanUp.CreatedAt,
            LastRunAt = cleanUp.LastRunAt,
            Removed = cleanUp.Removed
        });
    }

    public Task NoteRunAsync(AccountScope scope, Guid id, DateTimeOffset at, int removed, CancellationToken cancellationToken) => Of(scope).Where(row => row.Id == id)
        .ExecuteUpdateAsync(set => set.SetProperty(row => row.LastRunAt, at).SetProperty(row => row.Removed, row => row.Removed + removed), cancellationToken);

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) => Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    public async Task<IReadOnlyList<CleanUpDto>> ListDueAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        await database.CleanUps.Unscoped("what is cleared away once a day").Where(row => row.LastRunAt == null || row.LastRunAt < before).OrderBy(row => row.LastRunAt)
            .Select(ToDto).ToArrayAsync(cancellationToken);

    private IQueryable<CleanUpEntity> Of(AccountScope scope) =>
        database.CleanUps.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
