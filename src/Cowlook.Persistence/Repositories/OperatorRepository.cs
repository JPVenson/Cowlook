using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class OperatorRepository(CowlookDbContext database) : IOperatorRepository
{
    private static readonly string[] Unfinished = [SendStates.Scheduled, SendStates.Running, SendStates.Waiting];

    public async Task<IReadOnlyList<PrincipalOverviewDto>> ListPrincipalsAsync(string? address, CancellationToken cancellationToken) =>
        await database.Accounts.Unscoped("the operator asks who is here")
            .Where(account => account.IsPrimary && (address == null || account.Subject == address))
            .OrderBy(account => account.Address)
            .Select(account => new PrincipalOverviewDto(
                new AccountScope(new PrincipalId(account.PrincipalId), new AccountId(account.Id)), account.Address, account.DisplayName, account.CreatedAt,
                database.Principals.Where(principal => principal.Id == account.PrincipalId).Select(principal => principal.LastSignInAt).First(),
                database.Sessions.Where(session => session.PrincipalId == account.PrincipalId).Max(session => (DateTimeOffset?)session.LastActivityAt),
                database.Sessions.Count(session => session.PrincipalId == account.PrincipalId && session.EndedAt == null),
                database.AppPasswords.Any(password => password.AccountId == account.Id && !password.IsWithdrawn),
                database.Folders.Count(folder => folder.AccountId == account.Id),
                database.Messages.Count(message => message.AccountId == account.Id),
                database.Drafts.Count(draft => draft.AccountId == account.Id && draft.Revision > 1),
                database.SendOperations.Count(send => send.AccountId == account.Id && Unfinished.Contains(send.State)),
                database.SendOperations.Count(send => send.AccountId == account.Id && send.State == SendStates.Unknown),
                database.SendOperations.Where(send => send.AccountId == account.Id && Unfinished.Contains(send.State)).Min(send => send.NextAttemptAt)))
            .ToArrayAsync(cancellationToken);

    public async Task<StoreNumbersDto> CountAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var schema = (await database.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault() ?? "none";
        var bytes = await database.Database.SqlQuery<long>($"""SELECT pg_database_size(current_database()) AS "Value" """).SingleAsync(cancellationToken);
        var sends = database.SendOperations.Unscoped("how many messages wait");
        return new(schema, bytes,
            await database.Principals.Unscoped("how many people there are").CountAsync(cancellationToken),
            await database.Sessions.Unscoped("how many sessions are open").CountAsync(row => row.EndedAt == null, cancellationToken),
            await database.AppPasswords.Unscoped("how many grants the server holds").CountAsync(row => !row.IsWithdrawn, cancellationToken),
            await sends.CountAsync(row => Unfinished.Contains(row.State), cancellationToken),
            await sends.CountAsync(row => row.State == SendStates.Unknown, cancellationToken),
            await sends.Where(row => Unfinished.Contains(row.State) && row.NextAttemptAt < now).MinAsync(row => row.NextAttemptAt, cancellationToken));
    }

    public IAsyncEnumerable<AuditEventDto> ReadAuditAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        database.AuditEvents.Where(row => row.At >= since).OrderBy(row => row.At).ThenBy(row => row.Id)
            .Select(row => new AuditEventDto(row.At, row.Name, row.Reason,
                row.PrincipalId == null ? null : new PrincipalId(row.PrincipalId.Value), row.AccountId == null ? null : new AccountId(row.AccountId.Value),
                row.SessionId == null ? null : new SessionId(row.SessionId.Value), row.ClientAddress, row.UserAgent, row.TraceId, row.Detail))
            .AsAsyncEnumerable();

    public async Task<int> HoldAfterRestoreAsync(CancellationToken cancellationToken)
    {
        await database.ChangeScopes.Unscoped("every token from before a restore").ExecuteUpdateAsync(set => set
            .SetProperty(row => row.Generation, row => row.Generation + 1).SetProperty(row => row.Counter, row => row.Counter + 1), cancellationToken);
        return await database.SendOperations.Unscoped("what was on its way before a restore").Where(row => Unfinished.Contains(row.State))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, SendStates.Unknown).SetProperty(row => row.Stage, (string?)null)
                .SetProperty(row => row.NextAttemptAt, (DateTimeOffset?)null), cancellationToken);
    }
}
