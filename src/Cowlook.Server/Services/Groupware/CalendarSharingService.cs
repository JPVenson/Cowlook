using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Compose;
using NodaTime;
using NodaTime.Text;

namespace Cowlook.Server.Services.Groupware;

internal sealed class CalendarSharingService(
    ICalendarRepository calendars, IGroupwareAccountRepository groupware, IAccountRepository accounts, IGroupwareEngine engine, IAuditRepository audit, IUnitOfWork unitOfWork,
    IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock) : ICalendarSharingService
{
    private const int MaxBusyDays = 31;
    private const int MaxPeople = 50;

    public async Task<CalendarShareList> ListAsync(PrincipalScope scope, Guid calendarId, CancellationToken cancellationToken)
    {
        var calendar = await FindOwnAsync(scope, calendarId, cancellationToken);
        return await RunAsync(new(scope.PrincipalId, calendar.AccountId), sharing => ReadAsync(sharing, calendar), cancellationToken);
    }

    public async Task<CalendarShareList> ShareAsync(PrincipalScope scope, Guid calendarId, CalendarShareRequest request, CancellationToken cancellationToken)
    {
        var calendar = await FindOwnAsync(scope, calendarId, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        var rights = new CalendarRights(ToLevel(request.Normal), ToLevel(request.Private), ToLevel(request.Confidential), request.CanCreate, request.CanDelete);
        var person = request.Person == ShareLevels.Everybody ? null : ToAddress(request.Person, "/person");
        var list = await RunAsync(account, async sharing =>
        {
            if (person is not null && (await sharing.ListGrantsAsync(calendar.Listed.RemoteKey, CancellationToken.None)).All(grant => grant.Person != person))
            {
                await RequirePersonAsync(sharing, person, calendar.Listed.OwnerAddress, "/person");
            }

            await sharing.SetGrantAsync(calendar.Listed.RemoteKey, person, rights, CancellationToken.None);
            return await ReadAsync(sharing, calendar);
        }, cancellationToken);
        await NoteAsync(account, AuditEvents.CalendarShared, $"{person ?? ShareLevels.Everybody}: {request.Normal}, {request.Private}, {request.Confidential}"
            + $"{(request.CanCreate ? ", create" : "")}{(request.CanDelete ? ", delete" : "")}; {calendar.Listed.RemoteKey}");
        return list;
    }

    public async Task<CalendarShareList> UnshareAsync(PrincipalScope scope, Guid calendarId, string person, CancellationToken cancellationToken)
    {
        var calendar = await FindOwnAsync(scope, calendarId, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        var isChanged = false;
        var list = await RunAsync(account, async sharing =>
        {
            if ((await sharing.ListGrantsAsync(calendar.Listed.RemoteKey, CancellationToken.None)).FirstOrDefault(grant => grant.Person is not null && grant.Person == person) is { } grant)
            {
                await sharing.RemoveGrantAsync(calendar.Listed.RemoteKey, grant.IsGroup ? $"@{grant.Person}" : grant.Person!, CancellationToken.None);
                isChanged = true;
            }

            return await ReadAsync(sharing, calendar);
        }, cancellationToken);
        if (isChanged)
        {
            await NoteAsync(account, AuditEvents.CalendarUnshared, $"{person}; {calendar.Listed.RemoteKey}");
        }

        return list;
    }

    public async Task<SharedCalendarList> ListSharedAsync(PrincipalScope scope, Guid accountId, string owner, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, accountId, cancellationToken);
        var address = ToAddress(owner, "owner");
        var known = await calendars.ListAsync(scope, cancellationToken);
        return await RunAsync(account.Scope, async sharing =>
        {
            var name = await RequirePersonAsync(sharing, address, account.Address, "owner");
            var offered = await sharing.ListOfferedAsync(address, CancellationToken.None);
            return new SharedCalendarList(address, name == address ? null : name, [.. offered.Select(calendar => new SharedCalendar(KeyOf(calendar.Key), calendar.Name, calendar.Access.ToAccessName(),
                calendar.Contents.HasFlag(CalendarContents.Events), calendar.Contents.HasFlag(CalendarContents.Tasks), FindAdded(known, account.Id, address, KeyOf(calendar.Key)) is not null))]);
        }, cancellationToken);
    }

    public async Task<CalendarSummary> AddSharedAsync(PrincipalScope scope, SharedCalendarRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        var owner = ToAddress(request.Owner, "/owner");
        if (FindAdded(await calendars.ListAsync(scope, cancellationToken), account.Id, owner, request.Key) is null)
        {
            await engine.RunAsync(account.Scope, async (providers, services) =>
            {
                var sharing = providers.Calendars.Sharing ?? throw Unsupported();
                await RequirePersonAsync(sharing, owner, account.Address, "/owner");
                var offered = (await sharing.ListOfferedAsync(owner, CancellationToken.None)).FirstOrDefault(calendar => KeyOf(calendar.Key) == request.Key)
                    ?? throw GroupwareRefusedException.Invalid("/key", "This calendar is not shared with the person.");
                await sharing.SubscribeAsync(owner, offered.Key, CancellationToken.None);
                var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account.Scope, CancellationToken.None);
                await new GroupwareReader(account.Scope, scopes, objects, contacts, clock).ListCalendarsAsync(providers.Calendars, info, CancellationToken.None);
                return true;
            }, cancellationToken);

            // Its entries come over the stream. Nobody has to wait for them.
            _ = engine.SynchronizeAsync(account.Scope, CancellationToken.None).ContinueWith(static pass => _ = pass.Exception, TaskScheduler.Default);
        }

        return (FindAdded(await calendars.ListAsync(scope, cancellationToken), account.Id, owner, request.Key) ?? throw new ResourceNotFoundException("calendar"))
            .ToSummary(await groupware.FindAsync(account.Scope, cancellationToken));
    }

    public async Task<BusyTimes> ListBusyAsync(PrincipalScope scope, BusyQuery query, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, query.AccountId, cancellationToken);
        var zone = GroupwareInput.ToZone(query.Zone);
        if (query.To < query.From || query.To.DayNumber - query.From.DayNumber > MaxBusyDays)
        {
            throw GroupwareRefusedException.Invalid("/to", "The last day has to follow the first one and may be 31 days later.");
        }

        if (query.People.Count is 0 or > MaxPeople)
        {
            throw GroupwareRefusedException.Invalid("/people", "There have to be between 1 and 50 people.");
        }

        var addresses = query.People.Select((person, index) => ToAddress(person, $"/people/{index}")).ToList();
        var window = new Interval(StartOf(query.From), StartOf(query.To.AddDays(1)));
        var people = await RunAsync(account.Scope, sharing => sharing.ListBusyAsync(addresses, window, CancellationToken.None), cancellationToken);
        return new([.. people.Select(person => new PersonBusyTimes(person.Address, person.Busy is not null,
            [.. (person.Busy ?? []).Concat(person.BusyDays.Select(day => new Interval(zone.AtStartOfDay(day).ToInstant(), zone.AtStartOfDay(day.PlusDays(1)).ToInstant())))
                .Where(period => period.Start < window.End && period.End > window.Start).OrderBy(period => period.Start).ThenBy(period => period.End)
                .Select(period => new BusyPeriod(Print(Instant.Max(period.Start, window.Start)), Print(Instant.Min(period.End, window.End))))]))]);

        Instant StartOf(DateOnly day) => zone.AtStartOfDay(LocalDate.FromDateOnly(day)).ToInstant();
        string Print(Instant instant) => LocalDateTimePattern.GeneralIso.Format(instant.InZone(zone).LocalDateTime);
    }

    private static async Task<CalendarShareList> ReadAsync(ICalendarSharing sharing, CalendarDto calendar) =>
        new([.. (await sharing.ListGrantsAsync(calendar.Listed.RemoteKey, CancellationToken.None)).Select(grant => new CalendarShare(grant.Person ?? ShareLevels.Everybody,
            grant.Person is null ? "everybody" : grant.IsGroup ? "group" : "person", grant.Name, grant.Rights.Normal.ToName(), grant.Rights.Private.ToName(), grant.Rights.Confidential.ToName(),
            grant.Rights.CanCreate, grant.Rights.CanDelete))]);

    /// <summary>The last part of a path. The rest is the owner, whom the client knows.</summary>
    private static string KeyOf(string path) => Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);

    /// <summary>SOGo names a calendar of a colleague after both: the owner, an underscore, the name at the owner.</summary>
    private static CalendarDto? FindAdded(IReadOnlyList<CalendarDto> known, AccountId account, string owner, string key) => known.FirstOrDefault(calendar =>
        calendar.AccountId == account && calendar.Listed.Kind == CalendarKind.SharedWithMe && string.Equals(calendar.Listed.OwnerAddress, owner, StringComparison.OrdinalIgnoreCase)
        && KeyOf(calendar.Listed.RemoteKey).EndsWith($"_{key}", StringComparison.Ordinal));

    private static ShareLevel ToLevel(string name) => (ShareLevel)ShareLevels.All.ToList().IndexOf(name);

    private static string ToAddress(string text, string pointer) => AddressPattern.IsAddress(text.Trim().ToLowerInvariant())
        ? text.Trim().ToLowerInvariant() : throw GroupwareRefusedException.Invalid(pointer, "This is no mail address.");

    /// <summary>The server would take any name, and then somebody waits for a calendar that never comes.</summary>
    private static async Task<string> RequirePersonAsync(ICalendarSharing sharing, string address, string? own, string pointer) =>
        string.Equals(address, own, StringComparison.OrdinalIgnoreCase) ? throw GroupwareRefusedException.Invalid(pointer, "This is the person themselves.")
            : await sharing.FindPersonAsync(address, CancellationToken.None) ?? throw GroupwareRefusedException.Invalid(pointer, "There is no mailbox with this address at this mail server.");

    private static GroupwareRefusedException Unsupported() => new(ProblemCodes.UnsupportedByAccount, "The calendar server lets nobody share.");

    private Task<T> RunAsync<T>(AccountScope account, Func<ICalendarSharing, Task<T>> work, CancellationToken cancellationToken) =>
        engine.RunAsync(account, (providers, _) => work(providers.Calendars.Sharing ?? throw Unsupported()), cancellationToken);

    private async Task NoteAsync(AccountScope account, string name, string detail)
    {
        await using var transaction = await unitOfWork.BeginAsync(CancellationToken.None);
        audit.Add(new(clock.GetUtcNow(), name, null, account.PrincipalId, account.AccountId, Detail: detail));
        await transaction.CommitAsync(CancellationToken.None);
    }

    private async Task<CalendarDto> FindOwnAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var calendar = (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == id) ?? throw new ResourceNotFoundException("calendar");
        return calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.Sharing) ? calendar
            : throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "This calendar cannot be shared from here.");
    }

    private async Task<AccountDto> FindAccountAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id) ?? throw new ResourceNotFoundException("account");
}
