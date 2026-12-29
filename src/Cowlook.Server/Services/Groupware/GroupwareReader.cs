using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Contacts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Compares the calendars and address books of one account with the server and stores what has changed (architecture/09, 5.3 and 9.2).</summary>
internal sealed class GroupwareReader(
    AccountScope account, IServiceScopeFactory scopes, ObjectIndexer objects, ContactIndexer contacts, TimeProvider clock)
{
    /// <summary>The server's marker can hide a change. Once a day every version is compared.</summary>
    private static readonly TimeSpan FullInterval = TimeSpan.FromDays(1);

    private const int RebuildStep = 100;
    private const int ListAttempts = 5;

    private readonly PrincipalScope _principal = new(account.PrincipalId);
    private readonly Lock _gate = new();
    private Task<GroupwareAccountDto>? _account;
    private DateTimeOffset _nextMaintenance;

    /// <param name="noteLoading">Called if something is read for the first time, which takes longer.</param>
    public async Task RunAsync(IGroupwareProviders providers, bool withBooks, Action noteLoading, CancellationToken cancellationToken)
    {
        var info = await PrepareAsync(providers.Calendars, cancellationToken);
        var (calendars, markers) = await ListCalendarsAsync(providers.Calendars, info, cancellationToken);
        if (calendars.Any(calendar => calendar.ComparedAt is null && CalendarSourceKey.FindSource(calendar.Listed.RemoteKey) is null))
        {
            noteLoading();
        }

        await MaintainAsync(info, cancellationToken);

        // A calendar somebody waits for comes first, and what is elsewhere makes nobody wait for the own ones.
        foreach (var calendar in calendars.OrderBy(calendar => CalendarSourceKey.FindSource(calendar.Listed.RemoteKey) is not null).ThenByDescending(calendar => calendar.Preference.IsVisible))
        {
            await SkipIfGoneAsync(() => ReadCalendarAsync(providers.Calendars, calendar, markers[calendar.Listed.RemoteKey], info, cancellationToken));
        }

        if (withBooks)
        {
            await ReadBooksAsync(providers.Contacts, cancellationToken);
        }
    }

    /// <summary>Finds out who the person is at the server. A write needs that too, and may come before the first pass has got so far.</summary>
    public Task<GroupwareAccountDto> PrepareAsync(ICalendarProvider provider, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            // Whoever comes second waits for the same answer. After a failure the server is asked again.
            return _account is null or { IsCompleted: true, IsCompletedSuccessfully: false } ? _account = ReadAccountAsync(provider, cancellationToken) : _account;
        }
    }

    /// <summary>Reads the list of calendars and stores it if it has changed.</summary>
    /// <param name="made">A calendar somebody has just created, by its key. It gets the id its client chose, even if its server names it otherwise.</param>
    public async Task<(IReadOnlyList<CalendarDto> Calendars, IReadOnlyDictionary<string, string?> Markers)> ListCalendarsAsync(
        ICalendarProvider provider, GroupwareAccountDto info, CancellationToken cancellationToken, (string Key, CalendarId Id)? made = null)
    {
        for (var attempt = 0; attempt < ListAttempts; attempt++)
        {
            if (await TryListCalendarsAsync(provider, info, made, cancellationToken) is { } result)
            {
                return result;
            }
        }

        throw new ProviderException(ProviderErrorKind.Transient, "The list of calendars changes all the time.");
    }

    /// <returns>Null if a calendar was created, changed or deleted while the server was asked.</returns>
    private async Task<(IReadOnlyList<CalendarDto> Calendars, IReadOnlyDictionary<string, string?> Markers)?> TryListCalendarsAsync(
        ICalendarProvider provider, GroupwareAccountDto info, (string Key, CalendarId Id)? made, CancellationToken cancellationToken)
    {
        var position = await InScopeAsync(services => services.GetRequiredService<GroupwareStore>().GetListPositionAsync(account, StateTypes.Calendar, cancellationToken));
        var remote = await provider.ListCalendarsAsync(cancellationToken);
        if (remote.All(calendar => CalendarSourceKey.FindSource(calendar.Key) is not null) && info.CanCreateCalendars)
        {
            // SOGo makes the first calendar by itself. Elsewhere somebody has to.
            await provider.CreateCalendarAsync(new(Guid.CreateVersion7(), "Calendar", null, CalendarContents.Events | CalendarContents.Tasks), cancellationToken);
            remote = await provider.ListCalendarsAsync(cancellationToken);
        }

        var others = await ReadOthersAsync(services => services.GetRequiredService<ICalendarRepository>().ListAsync(_principal, cancellationToken), calendar => calendar.AccountId, cancellationToken);
        var serverDefault = FindDefault(remote);
        var listed = remote.Select(calendar => new ListedCalendarDto(calendar.Key, calendar.Name, calendar.Description, calendar.Color, calendar.OwnerAddress,
            calendar.Access, calendar.Kind, calendar.Contents, calendar.Capabilities, calendar == serverDefault)).ToList();
        return await InScopeAsync<(IReadOnlyList<CalendarDto>, IReadOnlyDictionary<string, string?>)?>(async services =>
        {
            var repository = services.GetRequiredService<ICalendarRepository>();
            var known = await repository.ListAsync(_principal, cancellationToken);
            if (!known.Select(calendar => calendar.Listed).ToHashSet().SetEquals(listed))
            {
                var ids = FindIds(listed.Select(calendar => calendar.RemoteKey), id => new CalendarId(id));
                if (made is { } added)
                {
                    ids[added.Key] = added.Id;
                }

                var isStored = await services.GetRequiredService<GroupwareStore>().TryReplaceListAsync(account, StateTypes.Calendar, position, async () =>
                {
                    await repository.ReplaceAllAsync(account, listed, ids, SuggestPreferences(listed, [.. known, .. others.Items]), clock.GetUtcNow(), cancellationToken);
                    await FollowAsync(repository, known, others, cancellationToken);
                }, cancellationToken);
                if (!isStored)
                {
                    return null;
                }

                known = await repository.ListAsync(_principal, cancellationToken);
            }
            else if (FindDefaults(known, others) is var (forEvents, forTasks)
                && (forEvents != known.FirstOrDefault(calendar => calendar.Preference.IsDefault)?.Id || forTasks != known.FirstOrDefault(calendar => calendar.Preference.IsDefaultTaskList)?.Id))
            {
                // The account that had the default is gone.
                await services.GetRequiredService<GroupwareStore>().ChangeAsync(account, StateTypes.Calendar, null, _ => FollowAsync(repository, known, others, cancellationToken), cancellationToken);
                known = await repository.ListAsync(_principal, cancellationToken);
            }

            return (known, (IReadOnlyDictionary<string, string?>)remote.ToDictionary(calendar => calendar.Key, calendar => calendar.ChangeMarker));
        });
    }

    /// <summary>Somebody can delete a calendar while it is read. The others go on, and the next pass finds out what is left.</summary>
    private static async Task SkipIfGoneAsync(Func<Task> read)
    {
        try
        {
            await read();
        }
        catch (Exception exception) when (exception is ResourceNotFoundException or ProviderException { Kind: ProviderErrorKind.NotFound })
        {
            // Its checkpoint has not moved, so nothing is lost if it is still there.
        }
    }

    /// <summary>The calendar in which invitations arrive. On SOGo it is the one that cannot be deleted.</summary>
    private static RemoteCalendar? FindDefault(IReadOnlyList<RemoteCalendar> calendars) => calendars
        .Where(calendar => calendar.Kind == CalendarKind.Own && calendar.Contents.HasFlag(CalendarContents.Events) && calendar.Capabilities.HasFlag(CalendarCapabilities.WriteEvents))
        .OrderBy(calendar => calendar.Capabilities.HasFlag(CalendarCapabilities.ManageCalendar)).ThenBy(calendar => calendar.Key, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>
    /// A calendar or an address book that cowlook has made is named after the id its client chose. It gets that id whoever sees it first,
    /// the command that made it or a synchronisation beside it.
    /// </summary>
    private static Dictionary<string, T> FindIds<T>(IEnumerable<string> keys, Func<Guid, T> toId) => keys
        .Select(key => (Key: key, IsId: Guid.TryParseExact(key.TrimEnd('/').Split('/')[^1], "D", out var id) && id.Version == 7, Id: id))
        .Where(item => item.IsId).DistinctBy(item => item.Id).ToDictionary(item => item.Key, item => toId(item.Id), StringComparer.Ordinal);

    private static Dictionary<string, CalendarPreferenceDto> SuggestPreferences(List<ListedCalendarDto> listed, IReadOnlyList<CalendarDto> known)
    {
        var used = known.Select(calendar => calendar.Preference.Color).Concat(listed.Select(calendar => calendar.Color).OfType<string>()).ToList();
        var position = known.Select(calendar => calendar.Preference.SortOrder).DefaultIfEmpty().Max();
        var result = new Dictionary<string, CalendarPreferenceDto>(StringComparer.Ordinal);
        foreach (var calendar in listed.OrderByDescending(calendar => calendar.IsServerDefault).ThenBy(calendar => calendar.Kind).ThenBy(calendar => calendar.Name, StringComparer.OrdinalIgnoreCase))
        {
            var color = calendar.Color ?? CalendarColors.Choose(used);
            used.Add(color);
            result.Add(calendar.RemoteKey, new(color, null, IsVisible: true, ++position, RemindersEnabled: calendar.Kind is CalendarKind.Own or CalendarKind.External, IsDefault: false, IsDefaultTaskList: false));
        }

        return result;
    }

    /// <summary>Takes over a colour that another program has set, and sees to it that there is one default calendar.</summary>
    private async Task FollowAsync(ICalendarRepository repository, IReadOnlyList<CalendarDto> before, OtherAccounts<CalendarDto> others, CancellationToken cancellationToken)
    {
        var calendars = await repository.ListAsync(_principal, cancellationToken);
        var (forEvents, forTasks) = FindDefaults(calendars, others);
        foreach (var calendar in calendars)
        {
            var old = before.FirstOrDefault(other => other.Id == calendar.Id)?.Listed.Color;
            var preference = calendar.Preference with
            {
                Color = calendar.Listed.Color is { } color && old is not null && color != old ? color : calendar.Preference.Color,
                IsDefault = calendar.Id == forEvents, IsDefaultTaskList = calendar.Id == forTasks
            };
            if (preference != calendar.Preference)
            {
                await repository.SetPreferenceAsync(account, calendar.Id, preference, cancellationToken);
            }
        }
    }

    /// <summary>
    /// A person has one default calendar for all accounts together. It belongs to the account they sign in with until they choose one of
    /// an added account.
    /// </summary>
    private static (CalendarId? ForEvents, CalendarId? ForTasks) FindDefaults(IReadOnlyList<CalendarDto> calendars, OtherAccounts<CalendarDto> others)
    {
        return (Choose(CalendarContents.Events, preference => preference.IsDefault), Choose(CalendarContents.Tasks, preference => preference.IsDefaultTaskList));

        CalendarId? Choose(CalendarContents contents, Func<CalendarPreferenceDto, bool> isChosen)
        {
            var usable = calendars.Where(calendar => calendar.Listed.Contents.HasFlag(contents) && calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents)).ToList();
            var chosen = usable.Find(calendar => isChosen(calendar.Preference));
            return (chosen ?? (!others.IsPrimary || others.Items.Any(calendar => isChosen(calendar.Preference)) ? null
                : usable.Find(calendar => calendar.Listed.IsServerDefault) ?? usable.FirstOrDefault()))?.Id;
        }
    }

    private async Task<GroupwareAccountDto> ReadAccountAsync(ICalendarProvider provider, CancellationToken cancellationToken)
    {
        var info = await provider.GetInfoAsync(cancellationToken);
        var result = new GroupwareAccountDto(info.UserAddresses, info.OrganizerAddresses is [var organizer, ..] ? organizer : null, info.Scheduling.OrganizerMail, info.Scheduling.Replies, info.CanCreateCalendars);
        await InScopeAsync(async services =>
        {
            await services.GetRequiredService<IGroupwareAccountRepository>().PutAsync(account, result, cancellationToken);
            return true;
        });
        return result;
    }

    private async Task ReadCalendarAsync(
        ICalendarProvider provider, CalendarDto calendar, string? marker, GroupwareAccountDto info, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var isFull = calendar.ComparedAt is not { } last || now - last > FullInterval;
        var position = await InScopeAsync(services => services.GetRequiredService<GroupwareStore>().GetPositionAsync(account, cancellationToken));
        var cache = new CacheView(this, services => services.GetRequiredService<ICalendarItemRepository>().ListVersionsAsync(account, calendar.Id, cancellationToken));
        if (calendar.ComparedAt is null)
        {
            // What is around today comes first, so that a view fills quickly.
            var today = Instant.FromDateTimeOffset(now);
            await StoreAsync(await provider.QueryRangeAsync(calendar.Listed.RemoteKey, new(today - Duration.FromDays(30), today + Duration.FromDays(90)), calendar.Listed.Contents, cancellationToken), []);
        }

        var hasSkipped = false;
        await foreach (var batch in provider.SyncAsync(new(calendar.Listed.RemoteKey, calendar.Checkpoint, marker, isFull, cache), cancellationToken))
        {
            hasSkipped |= batch.Upserts.Count + batch.RemovedKeys.Count != 0 && await StoreAsync(batch.Upserts, batch.RemovedKeys);
            if (batch.Checkpoint is { } checkpoint && (hasSkipped || isFull || checkpoint != calendar.Checkpoint))
            {
                await InScopeAsync(async services =>
                {
                    await services.GetRequiredService<GroupwareStore>().SetCheckpointAsync(account, calendar.Id, hasSkipped ? null : checkpoint, isFull ? now : null, cancellationToken);
                    return true;
                });
                if (calendar.ComparedAt is null)
                {
                    // It is complete now, which clients show.
                    await InScopeAsync(async services =>
                    {
                        await services.GetRequiredService<GroupwareStore>().ChangeAsync(account, StateTypes.Calendar, null, _ => Task.CompletedTask, cancellationToken);
                        return true;
                    });
                }
            }
        }

        Task<bool> StoreAsync(IReadOnlyList<RemoteObject> upserts, IReadOnlyList<string> removed)
        {
            var indexed = upserts.Select(item => objects.Index(item, null, info)).ToList();
            return InScopeAsync(services => services.GetRequiredService<GroupwareStore>().ApplyAsync(account, calendar.Id, indexed, removed, position, null, cancellationToken));
        }
    }

    /// <summary>Moves the period of the stored occurrences along, and reads objects again that an older version of cowlook has stored.</summary>
    private async Task MaintainAsync(GroupwareAccountDto info, CancellationToken cancellationToken)
    {
        if (clock.GetUtcNow() < _nextMaintenance)
        {
            return;
        }

        while (await InScopeAsync(async services =>
        {
            var repository = services.GetRequiredService<ICalendarItemRepository>();
            var outdated = await repository.ListOutdatedAsync(account, objects.VersionFor(info), objects.NeededUntil, RebuildStep, cancellationToken);
            foreach (var group in outdated.GroupBy(item => item.CalendarId))
            {
                await services.GetRequiredService<GroupwareStore>().ApplyAsync(account, group.Key,
                    [.. group.Select(item => objects.Index(new(item.RemoteKey, item.RemoteVersion, PayloadFormat.ICalendar, item.Raw), item.Id, info))], [], null, null, cancellationToken);
            }

            return outdated.Count == RebuildStep;
        }))
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        await InScopeAsync(async services =>
        {
            await services.GetRequiredService<IReminderStateRepository>().DeleteExpiredAsync(account, clock.GetUtcNow(), cancellationToken);
            return true;
        });
        _nextMaintenance = clock.GetUtcNow() + FullInterval;
    }

    private async Task ReadBooksAsync(IContactsProvider provider, CancellationToken cancellationToken)
    {
        var (books, markers) = await ListBooksAsync(provider, cancellationToken);
        if (books.All(book => book.Listed.Kind != AddressBookKind.Personal))
        {
            try
            {
                await provider.CreateAddressBookAsync(Guid.CreateVersion7(), "Contacts", cancellationToken);
                (books, markers) = await ListBooksAsync(provider, cancellationToken);
            }
            catch (ProviderException exception) when (exception.Kind is ProviderErrorKind.NotSupported or ProviderErrorKind.PermissionDenied or ProviderErrorKind.Rejected)
            {
                // Then there are only the ones of other people.
            }
        }

        foreach (var book in books)
        {
            await SkipIfGoneAsync(() => ReadBookAsync(provider, book, markers[book.Listed.RemoteKey], cancellationToken));
        }
    }

    /// <summary>
    /// The present one, because the person may have chosen it, otherwise the server's own choice. An address book that is added later never
    /// takes its place.
    /// </summary>
    private static string? FindDefaultBook(IReadOnlyList<RemoteAddressBook> remote, IReadOnlyList<AddressBookDto> known, OtherAccounts<AddressBookDto> others)
    {
        if (known.FirstOrDefault(book => book.Listed.IsDefault)?.Listed.RemoteKey is { } present
            && remote.Any(book => book.Key == present && book is { IsWritable: true, Kind: AddressBookKind.Personal or AddressBookKind.Shared }))
        {
            return present;
        }

        if (!others.IsPrimary || others.Items.Any(book => book.Listed.IsDefault))
        {
            return null;
        }

        var usable = remote.Where(book => book is { IsWritable: true, Kind: AddressBookKind.Personal }).ToList();
        return (usable.Find(book => book.IsDefault) ?? usable.MinBy(book => book.Key, StringComparer.Ordinal))?.Key;
    }

    /// <summary>Reads the list of address books and stores it if it has changed.</summary>
    /// <param name="made">An address book somebody has just created, by its key. It gets the id its client chose, even if its server names it otherwise.</param>
    public async Task<(IReadOnlyList<AddressBookDto> Books, IReadOnlyDictionary<string, string?> Markers)> ListBooksAsync(
        IContactsProvider provider, CancellationToken cancellationToken, (string Key, AddressBookId Id)? made = null)
    {
        for (var attempt = 0; attempt < ListAttempts; attempt++)
        {
            var position = await InScopeAsync(services => services.GetRequiredService<GroupwareStore>().GetListPositionAsync(account, StateTypes.AddressBook, cancellationToken));
            var others = await ReadOthersAsync(services => services.GetRequiredService<IContactRepository>().ListBooksAsync(_principal, cancellationToken), book => book.AccountId, cancellationToken);
            var remote = await provider.ListAddressBooksAsync(cancellationToken);
            var books = await InScopeAsync(async services =>
            {
                var repository = services.GetRequiredService<IContactRepository>();
                var known = await repository.ListBooksAsync(_principal, cancellationToken);
                var usual = FindDefaultBook(remote, known, others);
                var listed = remote.Select(book => new ListedAddressBookDto(book.Key, book.Name, book.Kind, book.IsWritable, book.CardVersion, book.Key == usual,
                    book.OwnerAddress, book.Capabilities)).ToList();
                if (known.Select(book => book.Listed).ToHashSet().SetEquals(listed))
                {
                    return known;
                }

                var ids = FindIds(listed.Select(book => book.RemoteKey), id => new AddressBookId(id));
                if (made is { } added)
                {
                    ids[added.Key] = added.Id;
                }

                return await services.GetRequiredService<GroupwareStore>().TryReplaceListAsync(account, StateTypes.AddressBook, position, () => repository.ReplaceBooksAsync(
                    account, listed, ids, clock.GetUtcNow(), cancellationToken), cancellationToken)
                    ? await repository.ListBooksAsync(_principal, cancellationToken) : null;
            });
            if (books is not null)
            {
                return (books, remote.ToDictionary(book => book.Key, book => book.ChangeMarker));
            }
        }

        throw new ProviderException(ProviderErrorKind.Transient, "The list of address books changes all the time.");
    }

    private async Task ReadBookAsync(IContactsProvider provider, AddressBookDto book, string? marker, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var isFull = book.ComparedAt is not { } last || now - last > FullInterval;
        if (book.Listed.Kind == AddressBookKind.Directory && !isFull)
        {
            // The people of the organisation do not change by the minute (architecture/09, 5.8).
            return;
        }

        var position = await InScopeAsync(services => services.GetRequiredService<GroupwareStore>().GetPositionAsync(account, cancellationToken));
        var cache = new CacheView(this, services => services.GetRequiredService<IContactRepository>().ListVersionsAsync(account, book.Id, cancellationToken));
        var hasSkipped = false;
        try
        {
            await foreach (var batch in provider.SyncAsync(new(book.Listed.RemoteKey, book.Checkpoint, marker, isFull, cache), cancellationToken))
            {
                await InScopeAsync(async services =>
                {
                    var store = services.GetRequiredService<GroupwareStore>();
                    if (batch.Upserts.Count + batch.RemovedKeys.Count != 0)
                    {
                        var indexed = batch.Upserts.Select(item => contacts.Index(item, null)).ToList();
                        await store.ChangeAsync(account, StateTypes.Contact, [book.Id.Value], async change => hasSkipped |=
                            await services.GetRequiredService<IContactRepository>().ApplyAsync(account, book.Id, indexed, batch.RemovedKeys, change, position, cancellationToken), cancellationToken);
                    }

                    if (batch.Checkpoint is { } checkpoint && (hasSkipped || isFull || checkpoint != book.Checkpoint))
                    {
                        await store.SetCheckpointAsync(account, book.Id, hasSkipped ? null : checkpoint, isFull ? now : null, cancellationToken);
                    }

                    return true;
                });
            }
        }
        catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.LimitExceeded)
        {
            // A directory of this size is not copied. It is asked again tomorrow.
            await InScopeAsync(async services =>
            {
                await services.GetRequiredService<GroupwareStore>().SetCheckpointAsync(account, book.Id, null, now, cancellationToken);
                return true;
            });
        }
    }

    /// <summary>What the other accounts of the person have. Only their choices are looked at, because those are made for all accounts together.</summary>
    private async Task<OtherAccounts<T>> ReadOthersAsync<T>(Func<IServiceProvider, Task<IReadOnlyList<T>>> read, Func<T, AccountId> accountOf, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScope>().Bind(_principal);
        var known = await scope.ServiceProvider.GetRequiredService<IAccountRepository>().ListAsync(_principal, cancellationToken);
        return new(known.Any(other => other.Id == account.AccountId && other.IsPrimary), [.. (await read(scope.ServiceProvider)).Where(item => accountOf(item) != account.AccountId)]);
    }

    /// <summary>One unit of work with one connection, which is given back before the server is asked again.</summary>
    private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<DataScope>().Bind(new SystemScope(account));
        return await work(scope.ServiceProvider);
    }

    /// <param name="IsPrimary">Whether the account that is read is the one the person signs in with.</param>
    private sealed record OtherAccounts<T>(bool IsPrimary, IReadOnlyList<T> Items);

    private sealed class CacheView(GroupwareReader reader, Func<IServiceProvider, Task<IReadOnlyList<CachedObjectVersion>>> read) : ICachedObjectView
    {
        public async IAsyncEnumerable<CachedObjectVersion> ReadAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var version in await reader.InScopeAsync(read))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return version;
            }
        }
    }
}
