using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CalendarSourceRepository(CowlookDbContext database) : ICalendarSourceRepository
{
    public async Task<IReadOnlyList<CalendarSourceDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var rows = await database.CalendarSources.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value).AsNoTracking()
            .OrderBy(row => row.CreatedAt).ThenBy(row => row.Id).ToArrayAsync(cancellationToken);
        return [.. rows.Select(row => new CalendarSourceDto(row.Id, new(scope.PrincipalId, new(row.AccountId)), row.Kind, row.Name, row.Host, row.UserName,
            row.ProtectedAccess, new(row.ReadAt, row.TriedAt, row.NextAt, row.Failures, row.Problem)))];
    }

    public void Add(CalendarSourceDto source, DateTimeOffset now) => database.CalendarSources.Add(new()
    {
        AccountId = source.Account.AccountId.Value,
        Id = source.Id,
        Kind = source.Kind,
        Name = source.Name,
        Host = source.Host,
        UserName = source.UserName,
        ProtectedAccess = source.ProtectedAccess,
        CreatedAt = now,
        ReadAt = source.State.ReadAt,
        TriedAt = source.State.TriedAt,
        NextAt = source.State.NextAt,
        Failures = source.State.Failures,
        Problem = source.State.Problem
    });

    public Task SetAccessAsync(
        AccountScope scope, Guid id, string host, string? userName, byte[] protectedAccess, DateTimeOffset now, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).ExecuteUpdateAsync(set => set.SetProperty(row => row.Host, host).SetProperty(row => row.UserName, userName)
            .SetProperty(row => row.ProtectedAccess, protectedAccess).SetProperty(row => row.NextAt, now).SetProperty(row => row.Failures, 0)
            .SetProperty(row => row.Problem, (string?)null), cancellationToken);

    public Task SetStateAsync(AccountScope scope, Guid id, byte[] usedAccess, CalendarSourceStateDto state, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id && row.ProtectedAccess == usedAccess).ExecuteUpdateAsync(set => set.SetProperty(row => row.ReadAt, state.ReadAt).SetProperty(row => row.TriedAt, state.TriedAt)
            .SetProperty(row => row.NextAt, state.NextAt).SetProperty(row => row.Failures, state.Failures).SetProperty(row => row.Problem, state.Problem), cancellationToken);

    public Task MakeDueAsync(PrincipalScope scope, DateTimeOffset triedBefore, DateTimeOffset now, CancellationToken cancellationToken) =>
        database.CalendarSources.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value && row.NextAt > now && (row.TriedAt == null || row.TriedAt < triedBefore))
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NextAt, now), cancellationToken);

    public Task DeleteAsync(AccountScope scope, Guid id, CancellationToken cancellationToken) =>
        Of(scope).Where(row => row.Id == id).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<CalendarSourceEntity> Of(AccountScope scope) =>
        database.CalendarSources.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
