using System.Linq.Expressions;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class OutboxRepository(CowlookDbContext database) : IOutboxRepository
{
    private static readonly Expression<Func<SendOperationEntity, SendOperationDto>> ToDto = row => new SendOperationDto(row.Id, new AccountId(row.AccountId), row.DraftId,
        row.State, row.Stage, row.FromAddress, row.Subject, row.Recipients, row.InternetMessageId, row.NotBefore, row.Deadline, row.NextAttemptAt, row.Attempts,
        row.DataStartedAt, row.BccHeader, row.Problem, row.Detail, row.Warnings, row.CreatedAt, row.FinishedAt, row.PartOf);

    public async Task<IReadOnlyList<SendOperationDto>> ListAsync(PrincipalScope scope, DateTimeOffset endedAfter, CancellationToken cancellationToken) =>
        await InScope(scope).Where(row => row.FinishedAt == null || row.FinishedAt > endedAfter).OrderByDescending(row => row.CreatedAt)
            .Select(ToDto).ToArrayAsync(cancellationToken);

    public Task<SendOperationDto?> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        InScope(scope).Where(row => row.Id == id).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<SendOperationDto>> ListHeldAsync(PrincipalScope scope, Guid partOf, CancellationToken cancellationToken) =>
        await InScope(scope).Where(row => row.PartOf == partOf && row.State == SendStates.Scheduled && row.NextAttemptAt == null).OrderBy(row => row.Id)
            .Select(ToDto).ToArrayAsync(cancellationToken);

    public void Add(AccountScope scope, SendOperationDto operation) => database.SendOperations.Add(new SendOperationEntity
    {
        AccountId = scope.AccountId.Value,
        Id = operation.Id,
        DraftId = operation.DraftId,
        State = operation.State,
        Stage = operation.Stage,
        FromAddress = operation.FromAddress,
        Subject = operation.Subject,
        Recipients = [.. operation.Recipients],
        InternetMessageId = operation.InternetMessageId,
        NotBefore = operation.NotBefore,
        Deadline = operation.Deadline,
        NextAttemptAt = operation.NextAttemptAt,
        Attempts = operation.Attempts,
        DataStartedAt = operation.DataStartedAt,
        BccHeader = operation.BccHeader,
        Problem = operation.Problem,
        Detail = operation.Detail,
        Warnings = [.. operation.Warnings],
        CreatedAt = operation.CreatedAt,
        FinishedAt = operation.FinishedAt,
        PartOf = operation.PartOf
    });

    public async Task<bool> UpdateAsync(
        AccountScope scope, SendOperationDto operation, IReadOnlyCollection<string> expectedStates, CancellationToken cancellationToken)
    {
        var expected = expectedStates.ToArray();
        var warnings = operation.Warnings.ToArray();
        return await Of(scope).Where(row => row.Id == operation.Id && expected.Contains(row.State)).ExecuteUpdateAsync(set => set
            .SetProperty(row => row.State, operation.State).SetProperty(row => row.Stage, operation.Stage)
            .SetProperty(row => row.NotBefore, operation.NotBefore).SetProperty(row => row.Deadline, operation.Deadline)
            .SetProperty(row => row.NextAttemptAt, operation.NextAttemptAt).SetProperty(row => row.Attempts, operation.Attempts)
            .SetProperty(row => row.DataStartedAt, operation.DataStartedAt).SetProperty(row => row.BccHeader, operation.BccHeader)
            .SetProperty(row => row.Problem, operation.Problem).SetProperty(row => row.Detail, operation.Detail)
            .SetProperty(row => row.Warnings, warnings).SetProperty(row => row.FinishedAt, operation.FinishedAt), cancellationToken) != 0;
    }

    public async Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        [.. (await Due().Where(row => row.NextAttemptAt <= now).OrderBy(row => row.NextAttemptAt)
            .Select(row => new { row.Id, row.AccountId, row.Account!.PrincipalId }).ToArrayAsync(cancellationToken))
            .Select(row => (new AccountScope(new(row.PrincipalId), new(row.AccountId)), row.Id))];

    public async Task<IReadOnlyList<(AccountScope Account, Guid Id)>> ListArrivedAsync(DateTimeOffset createdAfter, CancellationToken cancellationToken) =>
        [.. (await database.SendOperations.Unscoped("messages of unknown fate that have arrived").Where(row => row.State == SendStates.Unknown && row.PartOf == null && row.CreatedAt > createdAfter
                && database.MessageDetails.Any(message => message.AccountId == row.AccountId && message.InternetMessageId == row.InternetMessageId))
            .Select(row => new { row.Id, row.AccountId, row.Account!.PrincipalId }).ToArrayAsync(cancellationToken))
            .Select(row => (new AccountScope(new(row.PrincipalId), new(row.AccountId)), row.Id))];

    public async Task<IReadOnlySet<AccountId>> ListAccountsWithPendingAsync(DateTimeOffset dueBefore, CancellationToken cancellationToken) =>
        (await database.SendOperations.Unscoped("whose messages have not left").Where(row => row.FinishedAt == null && row.State != SendStates.Unknown && row.NotBefore < dueBefore)
            .Select(row => row.AccountId).Distinct().ToArrayAsync(cancellationToken)).Select(id => new AccountId(id)).ToHashSet();

    public Task<DateTimeOffset?> FindNextDueAsync(CancellationToken cancellationToken) => Due().MinAsync(row => row.NextAttemptAt, cancellationToken);

    public Task BringForwardAsync(PrincipalScope scope, DateTimeOffset now, CancellationToken cancellationToken) =>
        InScope(scope).Where(row => row.NextAttemptAt > now).ExecuteUpdateAsync(set => set.SetProperty(row => row.NextAttemptAt, now), cancellationToken);

    public async Task RecoverAsync(IReadOnlyCollection<AccountId> busy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var accounts = busy.Select(account => account.Value).ToArray();
        await database.Database.ExecuteSqlAsync($"""
            -- unscoped: what nobody works on any more
            UPDATE core.send_operation
               SET state = CASE WHEN stage = {SendStages.Submitting} AND data_started_at IS NOT NULL THEN {SendStates.Unknown} ELSE {SendStates.Scheduled} END,
                   next_attempt_at = CASE WHEN stage = {SendStages.Submitting} AND data_started_at IS NOT NULL THEN NULL ELSE {now} END
             WHERE state = {SendStates.Running} AND account_id <> ALL ({accounts})
            """, cancellationToken);
    }

    public Task DeleteEndedAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        database.SendOperations.Unscoped("operations that ended long ago").Where(row => row.FinishedAt < before).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<SendOperationEntity> Due() => database.SendOperations.Unscoped("what is due to be sent").Where(row => row.NextAttemptAt != null);

    private IQueryable<SendOperationEntity> InScope(PrincipalScope scope) => database.SendOperations.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<SendOperationEntity> Of(AccountScope scope) => InScope(new(scope.PrincipalId)).Where(row => row.AccountId == scope.AccountId.Value);
}
