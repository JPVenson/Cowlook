using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Sync;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Puts what the calendar server has confirmed into the store, together with the change counters, and announces it. Commands and the
/// synchronisation both end here.
/// </summary>
internal sealed class GroupwareStore(
    IUnitOfWork unitOfWork, IChangeScopeRepository changes, ICalendarItemRepository items, ICalendarRepository calendars, IContactRepository contacts,
    IGroupwareAccountRepository accounts, ChangePublisher publisher)
{
    /// <summary>Counter value of the last change of an account. What was written later is newer than what is about to be read.</summary>
    public async Task<long> GetPositionAsync(AccountScope scope, CancellationToken cancellationToken) =>
        (await changes.ListAsync(new(scope.PrincipalId), cancellationToken)).Single(entry => entry.AccountId == scope.AccountId).Changed.Values.DefaultIfEmpty().Max();

    public async Task<GroupwareAccountDto> GetAccountAsync(AccountScope scope, CancellationToken cancellationToken) =>
        await accounts.FindAsync(scope, cancellationToken)
        ?? throw new ProviderException(ProviderErrorKind.Unreachable, "The calendar server has not answered yet.");

    /// <param name="unlessChangedAfter">Of a synchronisation: where it began. Null for a command.</param>
    /// <returns>Whether something was left out because a command was faster.</returns>
    public async Task<bool> ApplyAsync(AccountScope scope, CalendarId calendarId, IReadOnlyList<IndexedObjectDto> objects,
        IReadOnlyCollection<string> removedKeys, long? unlessChangedAfter, CalendarId? leftCalendar, CancellationToken cancellationToken)
    {
        AppliedObjectsDto applied;
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            // An event or a task can always bring or take a reminder. Which of the two it is shows only afterwards.
            var change = await changes.AdvanceAsync(scope, StateTypes.Reminder, cancellationToken);
            applied = await items.ApplyAsync(scope, calendarId, objects, removedKeys, change, unlessChangedAfter, cancellationToken);
            if (applied is { HasEvents: false, HasTasks: false })
            {
                await transaction.CommitAsync(cancellationToken);
                return applied.HasSkipped;
            }

            foreach (var type in TypesOf(applied))
            {
                await changes.AdvanceAsync(scope, type, cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await PublishAsync(scope, TypesOf(applied), leftCalendar is { } other ? [calendarId.Value, other.Value] : [calendarId.Value], cancellationToken);
        return applied.HasSkipped;
    }

    public async Task RemoveAsync(AccountScope scope, CalendarObjectDto item, CancellationToken cancellationToken)
    {
        var type = item.IsTask ? StateTypes.Task : StateTypes.Event;
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await changes.AdvanceAsync(scope, StateTypes.Reminder, cancellationToken);
            await changes.AdvanceAsync(scope, type, cancellationToken);
            await items.RemoveAsync(scope, item.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await PublishAsync(scope, [type], [item.CalendarId.Value], cancellationToken);
    }

    /// <summary>Changes something and counts it as one kind of change.</summary>
    /// <param name="containers">The calendars or address books concerned, or null if it could be any.</param>
    public async Task ChangeAsync(
        AccountScope scope, string type, IReadOnlyList<Guid>? containers, Func<long, Task> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            await work(await changes.AdvanceAsync(scope, type, cancellationToken));
            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(scope, new Dictionary<string, IReadOnlyList<Guid>?> { [type] = containers }, cancellationToken);
    }

    /// <summary>Counter value of the last change of the list of calendars or of address books.</summary>
    /// <param name="type"><see cref="StateTypes.Calendar"/> or <see cref="StateTypes.AddressBook"/>.</param>
    public async Task<long> GetListPositionAsync(AccountScope scope, string type, CancellationToken cancellationToken) =>
        (await changes.ListAsync(new(scope.PrincipalId), cancellationToken)).Single(entry => entry.AccountId == scope.AccountId).Changed.GetValueOrDefault(type);

    /// <summary>Stores a list of calendars or address books, unless somebody has changed the stored one since the server was asked.</summary>
    /// <param name="position">Of <see cref="GetListPositionAsync"/>, read before the server was asked.</param>
    /// <returns>False if the list is out of date and has to be read again.</returns>
    public async Task<bool> TryReplaceListAsync(AccountScope scope, string type, long position, Func<Task> work, CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginAsync(cancellationToken))
        {
            // Any counter takes the lock. This one is announced to nobody, and it leaves the one of the list to be compared.
            await changes.AdvanceAsync(scope, StateTypes.Older, cancellationToken);
            if (await GetListPositionAsync(scope, type, cancellationToken) != position)
            {
                return false;
            }

            await changes.AdvanceAsync(scope, type, cancellationToken);
            await work();
            await transaction.CommitAsync(cancellationToken);
        }

        await publisher.PublishAsync(scope, new Dictionary<string, IReadOnlyList<Guid>?> { [type] = null }, cancellationToken);
        return true;
    }

    /// <summary>Remembers how far a synchronisation got. Nobody has to know, so nothing is counted.</summary>
    public Task SetCheckpointAsync(AccountScope scope, CalendarId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken) =>
        calendars.SetCheckpointAsync(scope, id, checkpoint, comparedAt, cancellationToken);

    /// <inheritdoc cref="SetCheckpointAsync(AccountScope, CalendarId, SyncCheckpoint?, DateTimeOffset?, CancellationToken)"/>
    public Task SetCheckpointAsync(AccountScope scope, AddressBookId id, SyncCheckpoint? checkpoint, DateTimeOffset? comparedAt, CancellationToken cancellationToken) =>
        contacts.SetCheckpointAsync(scope, id, checkpoint, comparedAt, cancellationToken);

    private static IEnumerable<string> TypesOf(AppliedObjectsDto applied) =>
        [.. applied.HasEvents ? [StateTypes.Event] : Array.Empty<string>(), .. applied.HasTasks ? [StateTypes.Task] : Array.Empty<string>()];

    private Task PublishAsync(AccountScope scope, IEnumerable<string> types, IReadOnlyList<Guid> containers, CancellationToken cancellationToken) =>
        publisher.PublishAsync(scope, types.ToDictionary<string, string, IReadOnlyList<Guid>?>(type => type, _ => containers).Append(new(StateTypes.Reminder, null))
            .ToDictionary(), cancellationToken);
}
