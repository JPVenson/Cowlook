using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class ReminderStateRepository(CowlookDbContext database) : IReminderStateRepository
{
    public async Task<IReadOnlyList<ReminderStateDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        await database.ReminderStates.Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value)
            .Select(row => new ReminderStateDto(new AccountId(row.AccountId), new CalendarId(row.CalendarId), row.Uid, row.OccurrenceKey, row.AlarmKey,
                row.SnoozedUntil, row.ExpiresAt)).ToArrayAsync(cancellationToken);

    public async Task PutAsync(AccountScope scope, ReminderStateDto state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var row = await Of(scope).AsTracking().SingleOrDefaultAsync(row => row.CalendarId == state.CalendarId.Value && row.Uid == state.Uid
            && row.OccurrenceKey == state.OccurrenceKey && row.AlarmKey == state.AlarmKey, cancellationToken);
        if (row is null)
        {
            if (!await database.Calendars.AnyAsync(row => row.Id == state.CalendarId.Value && row.AccountId == scope.AccountId.Value
                && row.Account!.PrincipalId == scope.PrincipalId.Value, cancellationToken))
            {
                throw new ResourceNotFoundException("calendar");
            }

            database.ReminderStates.Add(row = new()
            {
                AccountId = scope.AccountId.Value, CalendarId = state.CalendarId.Value, Uid = state.Uid, OccurrenceKey = state.OccurrenceKey, AlarmKey = state.AlarmKey
            });
        }

        (row.SnoozedUntil, row.ExpiresAt, row.UpdatedAt) = (state.SnoozedUntil?.ToUniversalTime(), state.ExpiresAt.ToUniversalTime(), now.ToUniversalTime());
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task DeleteExpiredAsync(AccountScope scope, DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = now.ToUniversalTime();
        return Of(scope).Where(row => row.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<ReminderStateEntity> Of(AccountScope scope) =>
        database.ReminderStates.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
