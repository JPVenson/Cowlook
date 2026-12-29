using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cowlook.Persistence.Repositories;

internal sealed class CalendarRepository(CowlookDbContext database) : ICalendarRepository
{
    public async Task<IReadOnlyList<CalendarDto>> ListAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var rows = await InScope(scope).Include(row => row.Preference).AsNoTracking()
            .OrderByDescending(row => row.Account!.IsPrimary).ThenBy(row => row.Account!.SortOrder).ThenBy(row => row.Account!.CreatedAt).ThenBy(row => row.AccountId).ThenBy(row => row.Preference!.SortOrder).ThenBy(row => row.Name)
            .ThenBy(row => row.Id).ToArrayAsync(cancellationToken);
        return [.. rows.Select(row => new CalendarDto(new(row.Id), new(row.AccountId),
            new(row.Container?.RemoteKey ?? "", row.Name, row.Description, row.ServerColor, row.OwnerAddress, row.Access, row.Kind, row.Contents,
                row.Capabilities, row.IsServerDefault),
            ToDto(row.Preference!), StoredCheckpoint.Read(row.Checkpoint), row.ComparedAt))];
    }

    public async Task ReplaceAllAsync(AccountScope scope, IReadOnlyList<ListedCalendarDto> calendars, IReadOnlyDictionary<string, CalendarId> ids,
        IReadOnlyDictionary<string, CalendarPreferenceDto> preferences, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var account = scope.AccountId.Value;
        var containers = await new ContainerStore(database, scope, ContainerEntity.Calendar).MatchAsync(
            [.. calendars.Select(calendar => calendar.RemoteKey)], ids.ToDictionary(pair => pair.Key, pair => pair.Value.Value), now, cancellationToken);
        var listed = containers.Values.Select(container => container.Id).ToHashSet();
        await Of(scope).Where(row => !listed.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        var rows = await Of(scope).AsTracking().ToDictionaryAsync(row => row.Id, cancellationToken);
        var known = await PreferencesOf(scope).AsTracking().ToDictionaryAsync(row => row.CalendarId, cancellationToken);
        foreach (var calendar in calendars)
        {
            var id = containers[calendar.RemoteKey].Id;
            if (!known.ContainsKey(id))
            {
                var preference = new CalendarPreferenceEntity { AccountId = account, CalendarId = id, Color = "" };
                Set(preference, preferences[calendar.RemoteKey]);
                database.CalendarPreferences.Add(preference);
            }

            if (!rows.TryGetValue(id, out var row))
            {
                database.Calendars.Add(row = new() { AccountId = account, Id = id, Name = calendar.Name });
            }

            (row.Name, row.Description, row.ServerColor, row.OwnerAddress) = (calendar.Name, calendar.Description, calendar.Color, calendar.OwnerAddress);
            (row.Access, row.Kind, row.Contents, row.Capabilities, row.IsServerDefault) =
                (calendar.Access, calendar.Kind, calendar.Contents, calendar.Capabilities, calendar.IsServerDefault);
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task SetPreferenceAsync(AccountScope scope, CalendarId id, CalendarPreferenceDto preference, CancellationToken cancellationToken)
    {
        var row = await PreferencesOf(scope).AsTracking().SingleOrDefaultAsync(row => row.CalendarId == id.Value, cancellationToken)
            ?? throw new ResourceNotFoundException("calendar");
        Set(row, preference);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task SetCheckpointAsync(
        AccountScope scope, CalendarId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken)
    {
        var text = StoredCheckpoint.Write(checkpoint);
        await Of(scope).Where(row => row.Id == id.Value).ExecuteUpdateAsync(
            set => set.SetProperty(row => row.Checkpoint, text).SetProperty(row => row.ComparedAt, row => comparedAt ?? row.ComparedAt), cancellationToken);
    }

    private static CalendarPreferenceDto ToDto(CalendarPreferenceEntity row) =>
        new(row.Color, row.NameOverride, row.IsVisible, row.SortOrder, row.RemindersEnabled, row.IsDefault, row.IsDefaultTaskList);

    private static void Set(CalendarPreferenceEntity row, CalendarPreferenceDto preference) =>
        (row.Color, row.NameOverride, row.IsVisible, row.SortOrder, row.RemindersEnabled, row.IsDefault, row.IsDefaultTaskList) =
        (preference.Color, preference.NameOverride, preference.IsVisible, preference.SortOrder, preference.RemindersEnabled, preference.IsDefault,
            preference.IsDefaultTaskList);

    private IQueryable<CalendarEntity> InScope(PrincipalScope scope) =>
        database.Calendars.Include(row => row.Container).Where(row => row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<CalendarEntity> Of(AccountScope scope) =>
        database.Calendars.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);

    private IQueryable<CalendarPreferenceEntity> PreferencesOf(AccountScope scope) =>
        database.CalendarPreferences.Where(row => row.AccountId == scope.AccountId.Value && row.Account!.PrincipalId == scope.PrincipalId.Value);
}
