using Cowlook.Contracts;
using Cowlook.Core.Configuration;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class CalendarService(
    ICalendarRepository calendars, ICalendarSourceRepository sources, ICalendarPublicationRepository publications, PublishingOptions publishing, IGroupwareAccountRepository groupware, IAccountRepository accounts, MailServers servers, GroupwareStore store, IGroupwareEngine engine,
    IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock) : ICalendarService
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(20);

    /// <summary>Whoever presses the button again and again does not trouble a server that belongs to others.</summary>
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMinutes(1);

    public async Task<CalendarListResponse> ListAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var known = await calendars.ListAsync(scope, cancellationToken);
        var infos = await ReadAccountsAsync(scope, cancellationToken);
        var added = await sources.ListAsync(scope, cancellationToken);
        var published = await ListPublishedAsync(scope, cancellationToken);
        return new(
            [
                // A calendar whose source was just removed is gone for the person, although the next synchronisation has yet to clean up.
                .. known.Where(calendar => CalendarSourceKey.FindSource(calendar.Listed.RemoteKey) is not { } id || added.Any(source => source.Id == id))
                    .Select(calendar => ToSummary(calendar, infos[calendar.AccountId], published))
            ],
            ToStatus(infos, known), [.. added.Select(source => source.ToSummary())]);
    }

    public async Task<CalendarSummary> CreateAsync(PrincipalScope scope, CalendarCreateRequest request, CancellationToken cancellationToken)
    {
        var account = await FindAccountAsync(scope, request.AccountId, cancellationToken);
        if (!request.HoldsEvents && !request.HoldsTasks)
        {
            throw GroupwareRefusedException.Invalid("/holdsTasks", "A calendar has to take events or tasks.");
        }

        var id = new CalendarId(request.Id);
        if ((await calendars.ListAsync(scope, cancellationToken)).All(calendar => calendar.Id != id))
        {
            await engine.RunAsync(account, async (providers, services) =>
            {
                var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);
                if (!info.CanCreateCalendars)
                {
                    throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The server creates no calendars.");
                }

                var contents = (request.HoldsEvents ? Model.CalendarContents.Events : 0) | (request.HoldsTasks ? Model.CalendarContents.Tasks : 0);
                var used = (await services.GetRequiredService<ICalendarRepository>().ListAsync(scope, CancellationToken.None)).Select(calendar => calendar.Preference.Color).ToList();
                var color = request.Color?.ToUpperInvariant() ?? CalendarColors.Choose(used);
                var made = await providers.Calendars.CreateCalendarAsync(new(request.Id, request.Name.Trim(), color, contents), CancellationToken.None);
                await ReaderFor(account).ListCalendarsAsync(providers.Calendars, info, CancellationToken.None, (made.Key, id));
                return true;
            }, cancellationToken);
        }

        return await DescribeAsync(scope, await FindAsync(scope, request.Id, cancellationToken), cancellationToken);
    }

    public async Task<CalendarSummary> ChangeAsync(PrincipalScope scope, Guid id, CalendarChangeRequest request, CancellationToken cancellationToken)
    {
        var calendar = await FindAsync(scope, id, cancellationToken);
        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        if ((request.IsDefault == true && !CanHold(calendar, Model.CalendarContents.Events)) || (request.IsDefaultTaskList == true && !CanHold(calendar, Model.CalendarContents.Tasks)))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "Nothing can be created in this calendar.");
        }

        var (name, color) = (request.Name?.Trim(), request.Color?.ToUpperInvariant());
        var capabilities = calendar.Listed.Capabilities;
        var renamesAtServer = name is not null && name != calendar.Name && calendar.Listed.Kind == Model.CalendarKind.Own && capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents);
        var colorsAtServer = color is not null && color != calendar.Listed.Color && capabilities.HasFlag(Model.CalendarCapabilities.ServerColor);
        if (request.MakesBusy is not null && !capabilities.HasFlag(Model.CalendarCapabilities.BusyChoice))
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The server of this calendar does not let anybody choose that.");
        }

        var makesBusy = request.MakesBusy is { } wanted && wanted == capabilities.HasFlag(Model.CalendarCapabilities.LeftOutOfBusy) ? request.MakesBusy : null;
        if (renamesAtServer || colorsAtServer || makesBusy is not null)
        {
            await engine.RunAsync(account, async (providers, services) =>
            {
                await providers.Calendars.UpdateCalendarAsync(calendar.Listed.RemoteKey, new(renamesAtServer ? name : null, colorsAtServer ? color : null, makesBusy), CancellationToken.None);
                await ReaderFor(account).ListCalendarsAsync(providers.Calendars, await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None), CancellationToken.None);
                return true;
            }, cancellationToken);
        }

        await store.ChangeAsync(account, StateTypes.Calendar, null, async _ =>
        {
            // Read again under the lock, because another browser may change something else at the same time.
            foreach (var other in await calendars.ListAsync(scope, cancellationToken))
            {
                var preference = other.Preference;
                var changed = other.Id != calendar.Id ? preference : preference with
                {
                    Color = color ?? preference.Color,
                    NameOverride = name is null ? preference.NameOverride : name == other.Listed.Name ? null : name,
                    IsVisible = request.IsVisible ?? preference.IsVisible,
                    SortOrder = request.SortOrder ?? preference.SortOrder,
                    RemindersEnabled = request.RemindersEnabled ?? preference.RemindersEnabled
                };
                changed = request.IsDefault == true ? changed with { IsDefault = other.Id == calendar.Id } : changed;
                changed = request.IsDefaultTaskList == true ? changed with { IsDefaultTaskList = other.Id == calendar.Id } : changed;
                if (changed != preference)
                {
                    await calendars.SetPreferenceAsync(new(scope.PrincipalId, other.AccountId), other.Id, changed, cancellationToken);
                }
            }
        }, cancellationToken);
        return await DescribeAsync(scope, await FindAsync(scope, id, cancellationToken), cancellationToken);
    }

    public async Task DeleteAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken)
    {
        var calendar = await FindAsync(scope, id, cancellationToken);
        var isLeaving = calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.Unsubscribe);
        if (!isLeaving && !calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.ManageCalendar))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "This calendar cannot be deleted.");
        }

        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        await engine.RunAsync(account, async (providers, services) =>
        {
            await (isLeaving && providers.Calendars.Sharing is { } sharing
                ? sharing.UnsubscribeAsync(calendar.Listed.RemoteKey, CancellationToken.None) : providers.Calendars.DeleteCalendarAsync(calendar.Listed.RemoteKey, CancellationToken.None));
            await ReaderFor(account).ListCalendarsAsync(providers.Calendars, await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None), CancellationToken.None);
            return true;
        }, cancellationToken);
    }

    public async Task<CalendarRefreshResponse> RefreshAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var known = await ListAccountsAsync(scope, cancellationToken);
        var now = clock.GetUtcNow();
        await sources.MakeDueAsync(scope, now - ShortestPause, now, cancellationToken);
        var passes = Task.WhenAll(known.Select(account => engine.SynchronizeAsync(account.Scope, CancellationToken.None)));
        var isComplete = true;
        try
        {
            await passes.WaitAsync(LongestWait, clock, cancellationToken);
        }
        catch (Exception exception) when (exception is TimeoutException or ProviderException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The state of the account says why.
            isComplete = false;
        }

        return new(isComplete, ToStatus(await ReadAccountsAsync(scope, cancellationToken), await calendars.ListAsync(scope, cancellationToken)));
    }

    private static bool CanHold(CalendarDto calendar, Model.CalendarContents contents) =>
        calendar.Listed.Contents.HasFlag(contents) && calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents);

    private GroupwareReader ReaderFor(AccountScope account) => new(account, scopes, objects, contacts, clock);

    private IReadOnlyList<CalendarAccountStatus> ToStatus(IReadOnlyDictionary<AccountId, GroupwareAccountDto?> infos, IReadOnlyList<CalendarDto> known) =>
        [.. infos.Select(info => (info.Key, info.Value, Activity: engine.GetActivity(info.Key)))
            .Select(item => new CalendarAccountStatus(item.Key.Value, item.Activity.State, item.Value?.CanCreateCalendars == true, item.Activity.CheckedAt, item.Activity.Problem,
                CanOpenShared: known.Any(calendar => calendar.AccountId == item.Key && calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.Sharing))))];

    private async Task<Dictionary<AccountId, GroupwareAccountDto?>> ReadAccountsAsync(PrincipalScope scope, CancellationToken cancellationToken)
    {
        var result = new Dictionary<AccountId, GroupwareAccountDto?>();
        foreach (var account in await ListAccountsAsync(scope, cancellationToken))
        {
            result[account.Id] = await groupware.FindAsync(account.Scope, cancellationToken);
        }

        return result;
    }

    private async Task<CalendarSummary> DescribeAsync(PrincipalScope scope, CalendarDto calendar, CancellationToken cancellationToken) =>
        ToSummary(calendar, await groupware.FindAsync(new(scope.PrincipalId, calendar.AccountId), cancellationToken), await ListPublishedAsync(scope, cancellationToken));

    private CalendarSummary ToSummary(CalendarDto calendar, GroupwareAccountDto? account, IReadOnlySet<CalendarId> published) => calendar.ToSummary(account) with
    {
        CanPublish = publishing.Calendars && CalendarPublishingService.IsPublishable(calendar), IsPublished = published.Contains(calendar.Id)
    };

    private async Task<IReadOnlySet<CalendarId>> ListPublishedAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        publishing.Calendars ? (await publications.ListAsync(scope, cancellationToken)).Select(publication => publication.CalendarId).ToHashSet() : new HashSet<CalendarId>();

    private async Task<CalendarDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == id) ?? throw new ResourceNotFoundException("calendar");

    /// <summary>Without the added accounts that are for mail only.</summary>
    private async Task<IReadOnlyList<AccountDto>> ListAccountsAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await accounts.ListAsync(scope, cancellationToken)).Where(account => servers.Find(account.BackEndId)?.HasCalendars == true)];

    private async Task<AccountScope> FindAccountAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await ListAccountsAsync(scope, cancellationToken)).FirstOrDefault(account => account.Id.Value == id)?.Scope ?? throw new ResourceNotFoundException("account");
}
