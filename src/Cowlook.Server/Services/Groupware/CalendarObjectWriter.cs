using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>
/// Changes events and tasks at the calendar server and then in the store (architecture/09, 9.3 and 9.4). It never overwrites what it
/// has not seen: if the object has changed there, the edit is made once more on the new text, unless both concern the same fields.
/// </summary>
internal sealed class CalendarObjectWriter(
    IGroupwareEngine engine, ObjectIndexer objects, ICalendarObjectEditor editor, TimeProvider clock)
{
    public async Task<CalendarObjectDto> CreateAsync(AccountScope account, CalendarDto calendar, CalendarItemId id, string pointer,
        Func<EditContext, GroupwareAccountDto, string> create, CancellationToken cancellationToken) =>
        await engine.RunAsync(account, async (providers, services) =>
        {
            var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, cancellationToken);
            return await StoreNewAsync(providers, services, calendar, id, id.Value.ToString("D"), Edit(() => create(ContextFor(info), info), pointer), info);
        }, cancellationToken);

    /// <summary>Stores a new object. One that is there already with the same content is the result of a repeated request.</summary>
    /// <param name="name">Name of the resource.</param>
    public async Task<CalendarObjectDto> StoreNewAsync(IGroupwareProviders providers, IServiceProvider services, CalendarDto calendar, CalendarItemId id, string name, string raw, GroupwareAccountDto info)
    {
        var account = new AccountScope(services.GetRequiredService<DataScope>().PrincipalId, calendar.AccountId);
        var result = await providers.Calendars.CreateAsync(new(calendar.Listed.RemoteKey, name, PayloadFormat.ICalendar, raw), CancellationToken.None);
        if (result.Current is not { } stored || (result.Outcome == WriteOutcome.AlreadyExists && objects.Parse(stored.Raw).Uid != objects.Parse(raw).Uid))
        {
            throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
        }

        return await StoreAsync(services, account, calendar.Id, id, stored, info);
    }

    /// <param name="edit">Makes the new text. Null means that nothing is left and the object is deleted.</param>
    /// <param name="concernsSame">Whether a change by somebody else concerns the same fields as the edit.</param>
    /// <param name="describe">What the caller gets to see if both collide.</param>
    /// <returns>The stored object, or null if it was deleted.</returns>
    public Task<CalendarObjectDto?> UpdateAsync(AccountScope account, CalendarItemId id, string? ifMatch, DateTimeZone zone,
        Func<string, EditContext, string?> edit, Func<ParsedCalendarObject, ParsedCalendarObject, bool> concernsSame,
        Func<IServiceProvider, CalendarObjectDto, Task<CurrentState>> describe, CancellationToken cancellationToken) =>
        engine.RunAsync(account, (providers, services) => UpdateAsync(providers, services, account, id, ifMatch, zone, edit, concernsSame, describe), cancellationToken);

    /// <summary>The same inside of a longer piece of work.</summary>
    public async Task<CalendarObjectDto?> UpdateAsync(IGroupwareProviders providers, IServiceProvider services, AccountScope account, CalendarItemId id, string? ifMatch, DateTimeZone zone,
        Func<string, EditContext, string?> edit, Func<ParsedCalendarObject, ParsedCalendarObject, bool> concernsSame,
        Func<IServiceProvider, CalendarObjectDto, Task<CurrentState>> describe)
    {
        var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);
        var current = await FindAsync(services, account, id);
        var calendar = await FindCalendarAsync(services, account, current.CalendarId);
        if (!calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The calendar is read-only.");
        }

        if (ifMatch is not null && ifMatch != "*" && ifMatch != GroupwareMapping.ToEtag(current.Change))
        {
            throw await CollideAsync(current);
        }

        for (var attempt = 0; ; attempt++)
        {
            var text = Edit(() => edit(Prepare(current.Raw), ContextFor(info)), "/set");
            if (text == current.Raw)
            {
                return current;
            }

            if (string.IsNullOrEmpty(current.RemoteVersion))
            {
                throw new GroupwareRefusedException(ProblemCodes.ProviderRefused, "The server names no version, so the entry cannot be changed safely.");
            }

            var result = text is null
                ? await providers.Calendars.DeleteAsync(current.RemoteKey, current.RemoteVersion, CancellationToken.None)
                : await providers.Calendars.UpdateAsync(new(current.RemoteKey, current.RemoteVersion, PayloadFormat.ICalendar, text), CancellationToken.None);
            if (text is null && result.Outcome is WriteOutcome.Applied or WriteOutcome.Gone)
            {
                await services.GetRequiredService<GroupwareStore>().RemoveAsync(account, current, CancellationToken.None);
                return null;
            }

            if (result.Current is not { } stored)
            {
                await services.GetRequiredService<GroupwareStore>().RemoveAsync(account, current, CancellationToken.None);
                throw new ResourceNotFoundException("calendar item");
            }

            var (previous, before) = (current.Raw, objects.Parse(current.Raw));
            current = await StoreAsync(services, account, current.CalendarId, id, stored, info);
            var hasWorked = result.Outcome == WriteOutcome.Applied
                || (result.Outcome == WriteOutcome.Unconfirmed && text is not null && Edit(() => edit(stored.Raw, ContextFor(info)), "/set") == stored.Raw);
            if (hasWorked)
            {
                return info.OrganizerMail == SchedulingMode.Server && calendar.Listed.Kind != CalendarKind.External && editor.RepeatSeries(previous, current.Raw, ContextFor(info)) is { } again
                    ? await RepeatAsync(current, again) : current;
            }

            if (attempt != 0 || ifMatch is not null && text is null || concernsSame(before, objects.Parse(stored.Raw)))
            {
                throw await CollideAsync(current);
            }
        }

        // The server would store floating times as UTC, so they get the zone in which the person sees them.
        string Prepare(string raw) => calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.FloatingTimes) ? raw : editor.ResolveFloatingTimes(raw, zone);

        // The change itself is stored by now. If this fails, only the copies of the attendees are behind until the next change.
        async Task<CalendarObjectDto> RepeatAsync(CalendarObjectDto now, string again)
        {
            try
            {
                var result = await providers.Calendars.UpdateAsync(new(now.RemoteKey, now.RemoteVersion, PayloadFormat.ICalendar, again), CancellationToken.None);
                return result is { Outcome: WriteOutcome.Applied, Current: { } stored } ? await StoreAsync(services, account, now.CalendarId, id, stored, info) : now;
            }
            catch (ProviderException exception) when (exception.Kind != ProviderErrorKind.Bug)
            {
                return now;
            }
        }

        async Task<GroupwareRefusedException> CollideAsync(CalendarObjectDto now) =>
            new(ProblemCodes.StateMismatch) { CurrentEtag = GroupwareMapping.ToEtag(now.Change), Current = await describe(services, now) };
    }

    /// <summary>Moves a whole object into another calendar of the account.</summary>
    public Task<CalendarObjectDto> MoveAsync(AccountScope account, CalendarItemId id, CalendarId targetId, CancellationToken cancellationToken) =>
        engine.RunAsync(account, async (providers, services) =>
        {
            var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);
            var current = await FindAsync(services, account, id);
            var (source, target) = (await FindCalendarAsync(services, account, current.CalendarId), await FindCalendarAsync(services, account, targetId));
            if (source.Id == target.Id)
            {
                return current;
            }

            if (!source.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents) || !target.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents))
            {
                throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The calendar is read-only.");
            }

            if (!target.Listed.Contents.HasFlag(current.IsTask ? CalendarContents.Tasks : CalendarContents.Events))
            {
                throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The calendar does not take such entries.");
            }

            var result = await providers.Calendars.MoveAsync(new(current.RemoteKey, current.RemoteVersion, PayloadFormat.ICalendar, current.Raw), target.Listed.RemoteKey, CancellationToken.None);
            if (result.Outcome == WriteOutcome.Conflict && result.Current is { } changed)
            {
                // Somebody has changed it a moment ago. That is no reason not to move it.
                result = await providers.Calendars.MoveAsync(changed, target.Listed.RemoteKey, CancellationToken.None);
            }

            switch (result)
            {
                case { Outcome: WriteOutcome.Applied, Current: { } moved }:
                    await services.GetRequiredService<GroupwareStore>().ApplyAsync(account, target.Id, [objects.Index(moved, id, info)], [], null, source.Id, CancellationToken.None);
                    return await FindAsync(services, account, id);
                case { Outcome: WriteOutcome.Gone }:
                    await services.GetRequiredService<GroupwareStore>().RemoveAsync(account, current, CancellationToken.None);
                    throw new ResourceNotFoundException("calendar item");
                case { Outcome: WriteOutcome.AlreadyExists }:
                    throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
                default:
                    throw new ProviderException(ProviderErrorKind.Transient, "The entry changes all the time.");
            }
        }, cancellationToken);

    public EditContext ContextFor(GroupwareAccountDto info) => new(Instant.FromDateTimeOffset(clock.GetUtcNow()), info.UserAddresses);

    public async Task<CalendarObjectDto> StoreAsync(
        IServiceProvider services, AccountScope account, CalendarId calendarId, CalendarItemId? id, RemoteObject stored, GroupwareAccountDto info)
    {
        await services.GetRequiredService<GroupwareStore>().ApplyAsync(account, calendarId, [objects.Index(stored, id, info)], [], null, null, CancellationToken.None);
        return id is { } known ? await FindAsync(services, account, known)
            : (await services.GetRequiredService<ICalendarItemRepository>().FindByUidAsync(account, UidKey.From(objects.Parse(stored.Raw).Uid ?? ""), CancellationToken.None))
                .First(item => item.CalendarId == calendarId);
    }

    public static async Task<CalendarDto> FindCalendarAsync(IServiceProvider services, AccountScope account, CalendarId id) =>
        (await services.GetRequiredService<ICalendarRepository>().ListAsync(new(account.PrincipalId), CancellationToken.None)).FirstOrDefault(calendar => calendar.Id == id && calendar.AccountId == account.AccountId)
        ?? throw new ResourceNotFoundException("calendar");

    /// <summary>Runs an edit and puts its refusals into the words of the API.</summary>
    /// <param name="pointer">Where the fields of the edit are in the request.</param>
    public static T Edit<T>(Func<T> edit, string pointer)
    {
        try
        {
            return edit();
        }
        catch (CalendarEditException exception)
        {
            throw GroupwareInput.From(exception, pointer);
        }
    }

    private static async Task<CalendarObjectDto> FindAsync(IServiceProvider services, AccountScope account, CalendarItemId id) =>
        await services.GetRequiredService<ICalendarItemRepository>().FindAsync(new(account.PrincipalId), id, CancellationToken.None) is { } item && item.AccountId == account.AccountId
            ? item
            : throw new ResourceNotFoundException("calendar item");
}
