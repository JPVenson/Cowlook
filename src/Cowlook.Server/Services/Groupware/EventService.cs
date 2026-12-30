using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Mail;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class EventService(
    ICalendarRepository calendars, ICalendarItemRepository items, IGroupwareAccountRepository groupware, IAccountRepository accounts, IGroupwareEngine engine,
    CalendarObjectWriter writer, CalendarTransfer transfer, ObjectIndexer objects, Model.ICalendarObjectEditor editor, Model.ICalendarObjectParser parser, Model.OccurrenceBuilder occurrences, TimeProvider clock) : IEventService
{
    private const int MaxRows = 5_000;

    /// <summary>Whoever gets more hits than this types another word.</summary>
    private const int MaxFound = 100;
    private static readonly TimeSpan MaxWindow = TimeSpan.FromDays(400);

    public async Task<EventWindow> QueryAsync(PrincipalScope scope, EventQuery query, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(query.Zone);
        if (query.End <= query.Start || query.End - query.Start > MaxWindow)
        {
            throw GroupwareRefusedException.Invalid("/end", "The window has to end after its start and may have 400 days.");
        }

        var known = await calendars.ListAsync(scope, cancellationToken);
        if (query.CalendarIds is { } wanted && wanted.Any(id => known.All(calendar => calendar.Id.Value != id)))
        {
            throw new ResourceNotFoundException("calendar");
        }

        var chosen = known.Where(calendar => calendar.Listed.Contents.HasFlag(Model.CalendarContents.Events)
            && (query.CalendarIds?.Contains(calendar.Id.Value) ?? calendar.Preference.IsVisible)).ToDictionary(calendar => calendar.Id);
        var window = new Interval(Instant.FromDateTimeOffset(query.Start), Instant.FromDateTimeOffset(query.End));
        var (rows, isTruncated) = await ListAsync(scope, chosen.Keys, window, zone, cancellationToken);
        return new([.. rows.Where(row => query.IncludeDeclined || !IsDeclined(row.Summary)).Select(row => row.ToSummary(chosen[row.CalendarId], zone))
                .OrderBy(row => row.DisplayStart, StringComparer.Ordinal).ThenBy(row => row.DisplayEnd, StringComparer.Ordinal).ThenBy(row => row.EventId)],
            isTruncated, [.. chosen.Values.Where(calendar => calendar.ComparedAt is null).Select(calendar => calendar.Id.Value)]);
    }

    public async Task<EventSearchResult> SearchAsync(PrincipalScope scope, EventSearch search, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(search.Zone);
        if (SearchText.ToWords(search.Text) is not { } words)
        {
            throw GroupwareRefusedException.Invalid("/text", "There is nothing to look for.");
        }

        var chosen = (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => calendar.Listed.Contents.HasFlag(Model.CalendarContents.Events)).ToDictionary(calendar => calendar.Id);
        var now = Instant.FromDateTimeOffset(clock.GetUtcNow());
        var localNow = GroupwareInput.ToLocalRange(now, zone);
        var rows = await items.SearchAsync(scope, chosen.Keys, words, now.ToDateTimeOffset(), localNow, MaxFound + 1, cancellationToken);
        var found = rows.Take(MaxFound).ToList();
        return new([.. found.Select(row => row.ToSummary(chosen[row.CalendarId], zone))],
            found.Count(row => row.End.Coarse > (row.Start.IsLocal ? localNow : now.ToDateTimeOffset())), rows.Count > MaxFound);
    }

    /// <summary>Everything that touches a window, in no particular order.</summary>
    internal async Task<(IReadOnlyList<OccurrenceDto> Rows, bool IsTruncated)> ListAsync(
        PrincipalScope scope, IReadOnlyCollection<CalendarId> chosen, Interval window, DateTimeZone zone, CancellationToken cancellationToken)
    {
        var (from, until) = (window.Start.ToDateTimeOffset(), window.End.ToDateTimeOffset());
        var rows = await items.ListOccurrencesAsync(scope, chosen, from, until, GroupwareInput.ToLocalRange(window.Start, zone),
            GroupwareInput.ToLocalRange(window.End, zone), MaxRows + 1, cancellationToken);
        if (window.Start < objects.StoredPeriod.Start || window.End > objects.StoredPeriod.End)
        {
            // Too far away from today: the series are not stored there and are worked out now.
            var addresses = new Dictionary<AccountId, IReadOnlyList<string>>();
            var series = await items.ListSeriesAsync(scope, chosen, from, until, cancellationToken);
            foreach (var account in series.Select(item => item.AccountId).Distinct())
            {
                addresses[account] = (await groupware.FindAsync(new(scope.PrincipalId, account), cancellationToken))?.UserAddresses ?? [];
            }

            rows = [.. rows.Where(row => !row.IsRecurring), .. series.SelectMany(item => objects.Expand(item, addresses[item.AccountId], window, zone)).Take(MaxRows + 1)];
        }

        return rows.Count > MaxRows ? (rows.Take(MaxRows).ToList(), true) : (rows, false);
    }

    public async Task<EventDetail> GetAsync(PrincipalScope scope, Guid id, string? occurrenceKey, string zone, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        return await DescribeAsync(calendars, groupware, scope, item, occurrenceKey, GroupwareInput.ToZone(zone, "zone"), cancellationToken);
    }

    public async Task<EventChangeResponse> CreateAsync(PrincipalScope scope, EventCreateRequest request, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(request.Zone);
        var calendar = await FindCalendarAsync(scope, request.CalendarId, cancellationToken);
        if (await items.FindAsync(scope, new(request.Id), cancellationToken) is { } existing)
        {
            // Sent once more after a lost answer.
            return existing.IsTask ? throw new GroupwareRefusedException(ProblemCodes.AlreadyExists)
                : new(await DescribeAsync(calendars, groupware, scope, existing, null, zone, cancellationToken));
        }

        var draft = request.Event;
        var (start, end) = GroupwareInput.ToTimes(draft.Start, draft.End, "/event");
        CheckFloating(calendar, start, "/event/start");
        var reminders = GroupwareInput.ToReminders(draft.Reminders ?? [], Model.ReminderAnchor.Start, "/event/reminders", CanMail(calendar));
        var recurrence = draft.Recurrence is { } repeat ? GroupwareInput.ToRecurrence(repeat, "/event/recurrence") : null;
        var organizerName = await FindNameAsync(scope, calendar.AccountId, cancellationToken);
        var stored = await writer.CreateAsync(new(scope.PrincipalId, calendar.AccountId), calendar, new(request.Id), "/event", (context, account) =>
        {
            var attendees = GroupwareInput.ToAttendees(draft.Attendees ?? [], account.UserAddresses, "/event/attendees");
            return editor.CreateEvent(new()
            {
                Uid = request.Id.ToString("D"),
                Start = start,
                End = end,
                Title = draft.Title ?? "",
                Location = draft.Location,
                Description = draft.Description,
                ShowAs = draft.ShowAs is { } showAs ? GroupwareInput.ToValue<Model.ShowAs>(showAs) : start.Kind == Model.TimeKind.Date ? Model.ShowAs.Free : Model.ShowAs.Busy,
                Classification = GroupwareInput.ToValue<Model.Classification>(draft.Classification),
                Categories = draft.Categories ?? [],
                JoinUrl = GroupwareInput.ToWebAddress(draft.JoinUrl, "/event/joinUrl"),
                Links = GroupwareInput.ToLinks(draft.Links ?? [], "/event/links"),
                Reminders = reminders,
                Recurrence = recurrence,
                Attendees = attendees,
                Organizer = attendees.Count == 0 ? null : ToOrganizer(calendar, account, organizerName)
            }, context);
        }, cancellationToken);
        return new(await DescribeAsync(calendars, groupware, scope, stored, null, zone, cancellationToken));
    }

    public async Task<EventChangeResponse> ChangeAsync(PrincipalScope scope, Guid id, EventChangeRequest request, string? ifMatch, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(request.Zone);
        var item = await FindAsync(scope, id, cancellationToken);
        var calendar = await FindCalendarAsync(scope, item.CalendarId.Value, cancellationToken);
        var info = await groupware.FindAsync(new(scope.PrincipalId, item.AccountId), cancellationToken) ?? throw new ResourceNotFoundException("account");
        var content = objects.Parse(item.Raw);
        var key = content.IsRecurring || content.Main is null ? request.OccurrenceKey : null;
        var extent = content.IsRecurring || content.Main is null ? request.Scope : "all";
        if (extent != "all" && key is null)
        {
            throw GroupwareRefusedException.Invalid("/occurrenceKey", "Which occurrence is meant?");
        }

        var patch = await ToPatchAsync(scope, request, extent, calendar, info, cancellationToken);
        CheckRights(content, key, info, patch, extent);
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        var handling = GroupwareInput.ToValue<Model.ExceptionHandling>(request.Exceptions);
        if (extent == "following" && !IsFirst(content, key!))
        {
            return await SplitAsync(scope, account, calendar, item, key!, patch, handling, request.NewEventId ?? Guid.CreateVersion7(), ifMatch, zone, cancellationToken);
        }

        var isOne = extent == "this";
        var stored = await writer.UpdateAsync(account, item.Id, ifMatch, zone,
            (raw, context) => isOne ? editor.UpdateEventOccurrence(raw, key!, patch, context) : editor.UpdateEvent(raw, patch, handling, context),
            (before, after) => EventComparison.ConcernsSame(patch, FindItem(before, isOne ? key : null), FindItem(after, isOne ? key : null)),
            (services, current) => DescribeCurrentAsync(services, scope, current, isOne ? key : null, zone), cancellationToken);
        return new(await DescribeAsync(calendars, groupware, scope, stored!, isOne ? key : null, zone, cancellationToken));
    }

    public async Task DeleteAsync(PrincipalScope scope, Guid id, string extent, string? occurrenceKey, string? ifMatch, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        var content = objects.Parse(item.Raw);
        var isSeries = content.IsRecurring || content.Main is null;
        if (extent is not ("all" or "this" or "following"))
        {
            throw GroupwareRefusedException.Invalid("scope", "One of all, this and following is needed.");
        }

        if (isSeries && extent != "all" && occurrenceKey is null)
        {
            throw GroupwareRefusedException.Invalid("occurrenceKey", "Which occurrence is meant?");
        }

        if (isSeries && extent == "following")
        {
            CheckOrganizer(content, await groupware.FindAsync(new(scope.PrincipalId, item.AccountId), cancellationToken));
        }

        await writer.UpdateAsync(new(scope.PrincipalId, item.AccountId), item.Id, ifMatch, DateTimeZone.Utc, (raw, context) => !isSeries || extent == "all" ? null
                : extent == "this" ? editor.DeleteOccurrence(raw, occurrenceKey!, context) : editor.TruncateSeries(raw, occurrenceKey!, context),
            (_, _) => false, (services, current) => DescribeCurrentAsync(services, scope, current, null, DateTimeZone.Utc), cancellationToken);
    }

    public Task MoveAsync(PrincipalScope scope, Guid id, ItemMoveRequest request, CancellationToken cancellationToken) => transfer.MoveAsync(scope, id, isTask: false, request, cancellationToken);

    public async Task<EventChangeResponse> AnswerAsync(PrincipalScope scope, Guid id, EventAnswerRequest request, CancellationToken cancellationToken)
    {
        var zone = GroupwareInput.ToZone(request.Zone);
        var item = await FindAsync(scope, id, cancellationToken);
        var info = await groupware.FindAsync(new(scope.PrincipalId, item.AccountId), cancellationToken) ?? throw new ResourceNotFoundException("account");
        if ((await FindCalendarAsync(scope, item.CalendarId.Value, cancellationToken)).Listed.Kind == Model.CalendarKind.External)
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "Nobody here would tell the organiser.");
        }

        var content = objects.Parse(item.Raw);
        var key = content.IsRecurring || content.Main is null ? request.OccurrenceKey : null;
        var me = Model.MyParticipation.Of(FindItem(content, key) ?? throw new ResourceNotFoundException("occurrence"), info.UserAddresses);
        if (me.Address is not { } address)
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "The person is not invited.");
        }

        var to = ToDelegate(request, info);
        var stored = await writer.UpdateAsync(new(scope.PrincipalId, item.AccountId), item.Id, null, zone,
            (raw, context) => to is null ? editor.SetResponse(raw, key, address, GroupwareInput.ToValue<Model.ResponseStatus>(request.Response), context) : editor.SendDelegate(raw, key, address, to, context), (_, _) => false,
            (services, current) => DescribeCurrentAsync(services, scope, current, key, zone), cancellationToken);
        return new(await DescribeAsync(calendars, groupware, scope, stored!, key, zone, cancellationToken));
    }

    /// <returns>Null for every other answer.</returns>
    private static Model.AttendeeDraft? ToDelegate(EventAnswerRequest request, GroupwareAccountDto info) => (request.Response == "delegated", request.DelegateTo) switch
    {
        (false, null) => null,
        (true, { } person) => info.Replies != Model.SchedulingMode.Server ? throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "Nobody here would tell the organiser and the delegate.")
            : GroupwareInput.ToAttendees([person], info.UserAddresses, "/delegateTo")[0],
        _ => throw GroupwareRefusedException.Invalid("/delegateTo", "A person belongs to the answer \"delegated\" and to no other.")
    };

    /// <summary>The item that describes an occurrence, or the single event or series.</summary>
    internal static Model.CalendarEvent? FindItem(Model.ParsedCalendarObject content, string? key) => key is null
        ? content.Events.FirstOrDefault(item => item.RecurrenceId is null) ?? content.Events.FirstOrDefault()
        : content.Events.FirstOrDefault(item => item.RecurrenceId is not null && ObjectIndexer.KeyOf(item) == key) ?? content.Events.FirstOrDefault(item => item.RecurrenceId is null);

    internal static bool IsDeclined(ItemSummaryDto summary) =>
        summary is { MyRole: Model.ParticipationRole.Attendee, MyResponse: Model.ResponseStatus.Declined };

    /// <summary>Everything about an event, with the repositories of whichever unit of work asks.</summary>
    internal async Task<EventDetail> DescribeAsync(ICalendarRepository inCalendars, IGroupwareAccountRepository inAccounts, PrincipalScope scope, CalendarObjectDto stored,
        string? key, DateTimeZone zone, CancellationToken cancellationToken)
    {
        var calendar = (await inCalendars.ListAsync(scope, cancellationToken)).Single(calendar => calendar.Id == stored.CalendarId);
        var addresses = (await inAccounts.FindAsync(new(scope.PrincipalId, stored.AccountId), cancellationToken))?.UserAddresses ?? [];
        var content = objects.Parse(stored.Raw);
        var item = FindItem(content, content.IsRecurring || content.Main is null ? key : null) ?? throw new ResourceNotFoundException("event");
        var (start, end) = (item.Start, item.End);
        var occurrenceKey = "";
        if (item.RecurrenceId is not null)
        {
            occurrenceKey = ObjectIndexer.KeyOf(item);
        }
        else if (content.IsRecurring && key is not null)
        {
            start = occurrences.FindOccurrence(item, key, Model.ExpansionLimits.Default) ?? throw new ResourceNotFoundException("occurrence");
            end = Model.OccurrenceBuilder.EndOf(item, start);
            occurrenceKey = key;
        }

        var row = new OccurrenceDto(stored.Id, stored.AccountId, stored.CalendarId, stored.Uid, occurrenceKey, item.RecurrenceId is null ? "" : occurrenceKey,
            CalendarTimeDto.From(start), CalendarTimeDto.From(end), content.IsRecurring, ObjectIndexer.Summarize(item, addresses), stored.Change);
        var series = content.Main as Model.CalendarEvent;
        return new(row.ToSummary(calendar, zone), item.Description, [.. item.Attendees.Select(attendee => attendee.ToSummary(addresses))],
            [.. item.Reminders.Select(reminder => reminder.ToSummary())], series?.Recurrence.ToContract(),
            content.IsRecurring ? CalendarTimeDto.From(series!.Start).ToContract() : null,
            content.IsRecurring ? content.Events.Count(other => other.RecurrenceId is not null) + series!.Recurrence!.ExcludedDates.Count : 0,
            !content.Marks.HasFlag(Model.CalendarObjectMarks.HasSeveralRules) && !content.Marks.HasFlag(Model.CalendarObjectMarks.HasSeveralUids),
            content.Marks.HasFlag(Model.CalendarObjectMarks.ZoneFallback),
            [.. item.Attachments.Select(attachment => new EventAttachment(attachment.FileName, attachment.MediaType, attachment.Uri, attachment.InlineLength, attachment.InlineId))]);
    }

    private async Task<CurrentState> DescribeCurrentAsync(IServiceProvider services, PrincipalScope scope, CalendarObjectDto current, string? key, DateTimeZone zone)
    {
        var (inCalendars, inAccounts) = (services.GetRequiredService<ICalendarRepository>(), services.GetRequiredService<IGroupwareAccountRepository>());
        try
        {
            return new(Event: await DescribeAsync(inCalendars, inAccounts, scope, current, key, zone, CancellationToken.None));
        }
        catch (ResourceNotFoundException)
        {
            // The occurrence is gone, so the series has to do.
            return new(Event: await DescribeAsync(inCalendars, inAccounts, scope, current, null, zone, CancellationToken.None));
        }
    }

    /// <summary>
    /// "This and all following". The new series is stored first: if something breaks in between, there are entries twice that can be seen,
    /// and none is lost (architecture/09, 8.7).
    /// </summary>
    private async Task<EventChangeResponse> SplitAsync(PrincipalScope scope, AccountScope account, CalendarDto calendar, CalendarObjectDto item, string key, Model.EventPatch patch,
        Model.ExceptionHandling handling, Guid newId, string? ifMatch, DateTimeZone zone, CancellationToken cancellationToken)
    {
        if (await items.FindAsync(scope, new(newId), cancellationToken) is not { } existing)
        {
            await engine.RunAsync(account, async (providers, services) =>
            {
                var info = await services.GetRequiredService<GroupwareStore>().GetAccountAsync(account, CancellationToken.None);
                var fresh = await services.GetRequiredService<ICalendarItemRepository>().FindAsync(scope, item.Id, CancellationToken.None) ?? throw new ResourceNotFoundException("event");
                if (ifMatch is not null && ifMatch != "*" && ifMatch != GroupwareMapping.ToEtag(fresh.Change))
                {
                    throw new GroupwareRefusedException(ProblemCodes.StateMismatch)
                    {
                        CurrentEtag = GroupwareMapping.ToEtag(fresh.Change), Current = await DescribeCurrentAsync(services, scope, fresh, null, zone)
                    };
                }

                var raw = calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes) ? fresh.Raw : editor.ResolveFloatingTimes(fresh.Raw, zone);
                var split = CalendarObjectWriter.Edit(() => editor.SplitEventSeries(raw, key, newId.ToString("D"), patch, handling, writer.ContextFor(info)), "/set");
                var notes = services.GetRequiredService<ICalendarItemRepository>();
                await notes.NoteSplitAsync(account, new(item.Id, key, newId), CancellationToken.None);
                CalendarObjectDto following;
                try
                {
                    following = await writer.StoreNewAsync(providers, services, calendar, new(newId), newId.ToString("D"), split.Following, info);
                }
                catch (GroupwareRefusedException)
                {
                    // The id belongs to something else, which must not end this series later.
                    await notes.ForgetSplitAsync(account, item.Id, CancellationToken.None);
                    throw;
                }

                try
                {
                    await writer.UpdateAsync(providers, services, account, item.Id, null, zone, (text, context) => text == fresh.Raw ? split.Original : editor.TruncateSeries(text, key, context),
                        (_, _) => true, (inner, current) => DescribeCurrentAsync(inner, scope, current, null, zone));
                    await notes.ForgetSplitAsync(account, item.Id, CancellationToken.None);
                }
                catch (Exception exception) when (exception is ProviderException or GroupwareRefusedException or ResourceNotFoundException)
                {
                    // Without its other half the new series would be a second one. If this fails as well, the person sees both.
                    await providers.Calendars.DeleteAsync(following.RemoteKey, following.RemoteVersion!, CancellationToken.None);
                    await services.GetRequiredService<GroupwareStore>().RemoveAsync(account, following, CancellationToken.None);
                    await notes.ForgetSplitAsync(account, item.Id, CancellationToken.None);
                    throw;
                }

                return true;
            }, cancellationToken);
        }

        else
        {
            // Sent once more. If the server stopped between the two writes, the old series still has to be shortened. That is right only
            // if the other half is really there: shortening it because of the id of some other event would lose appointments.
            await writer.UpdateAsync(account, item.Id, null, zone, (text, context) =>
            {
                Model.SplitSeriesResult split;
                try
                {
                    split = editor.SplitEventSeries(text, key, newId.ToString("D"), patch, handling, context);
                }
                catch (Model.CalendarEditException exception) when (exception.Problem == Model.CalendarEditProblem.OccurrenceNotFound)
                {
                    return text;
                }

                return EventComparison.IsSameEvent(objects.Parse(split.Following), objects.Parse(existing.Raw)) ? split.Original
                    : throw new GroupwareRefusedException(ProblemCodes.AlreadyExists, "The id of the new series belongs to something else.");
            }, (_, _) => true, (services, current) => DescribeCurrentAsync(services, scope, current, null, zone), cancellationToken);
            await items.ForgetSplitAsync(account, item.Id, cancellationToken);
        }

        return new(await GetAsync(scope, item.Id.Value, null, zone.Id, cancellationToken), await GetAsync(scope, newId, null, zone.Id, cancellationToken));
    }

    private async Task<Model.EventPatch> ToPatchAsync(
        PrincipalScope scope, EventChangeRequest request, string extent, CalendarDto calendar, GroupwareAccountDto info, CancellationToken cancellationToken)
    {
        var set = request.Set;
        if ((set.Start is null) != (set.End is null))
        {
            throw GroupwareRefusedException.Invalid("/set/end", "Start and end change together.");
        }

        if (extent == "this" && (set.Recurrence is not null || request.StopRepeating))
        {
            throw GroupwareRefusedException.Invalid("/set/recurrence", "A single occurrence has no recurrence.");
        }

        (Model.EventTime Start, Model.EventTime End)? times = set is { Start: { } start, End: { } end } ? GroupwareInput.ToTimes(start, end, "/set") : null;
        if (times is { } changed)
        {
            CheckFloating(calendar, changed.Start, "/set/start");
        }

        var attendees = set.Attendees is { } people ? GroupwareInput.ToAttendees(people, info.UserAddresses, "/set/attendees") : null;
        return new()
        {
            Times = times,
            Title = GroupwareInput.ToChange(set.Title),
            Location = GroupwareInput.ToChange(set.Location),
            Description = GroupwareInput.ToChange(set.Description),
            ShowAs = set.ShowAs is { } showAs ? GroupwareInput.ToValue<Model.ShowAs>(showAs) : null,
            Classification = set.Classification is { } classification ? GroupwareInput.ToValue<Model.Classification>(classification) : null,
            Categories = set.Categories,
            JoinUrl = GroupwareInput.ToChange(set.JoinUrl is { Length: > 0 } ? GroupwareInput.ToWebAddress(set.JoinUrl, "/set/joinUrl") : set.JoinUrl),
            Links = set.Links is { } links ? GroupwareInput.ToLinks(links, "/set/links") : null,
            Reminders = set.Reminders is { } reminders ? GroupwareInput.ToReminders(reminders, Model.ReminderAnchor.Start, "/set/reminders", CanMail(calendar)) : null,
            Recurrence = GroupwareInput.ChangeIf(request.StopRepeating || set.Recurrence is not null,
                request.StopRepeating || set.Recurrence is not { } recurrence ? null : GroupwareInput.ToRecurrence(recurrence, "/set/recurrence")),
            Attendees = attendees,
            Organizer = attendees is { Count: > 0 } ? ToOrganizer(calendar, info, await FindNameAsync(scope, calendar.AccountId, cancellationToken)) : null
        };
    }

    /// <summary>In a meeting of somebody else only what concerns nobody but the person can be changed.</summary>
    private static bool CanMail(CalendarDto calendar) => calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.EmailReminders);

    private static void CheckRights(Model.ParsedCalendarObject content, string? key, GroupwareAccountDto info, Model.EventPatch patch, string extent)
    {
        var item = FindItem(content, key) ?? throw new ResourceNotFoundException("occurrence");
        if (GroupwareMapping.IsMine(ObjectIndexer.Summarize(item, info.UserAddresses)))
        {
            return;
        }

        var isPrivate = patch is { Times: null, Title: null, Location: null, Description: null, Recurrence: null, Attendees: null, Status: null, JoinUrl: null, Links: null };
        if (!isPrivate || extent == "following")
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "Only the organiser can change this meeting.");
        }
    }

    private static void CheckOrganizer(Model.ParsedCalendarObject content, GroupwareAccountDto? info)
    {
        if (FindItem(content, null) is { } item && !GroupwareMapping.IsMine(ObjectIndexer.Summarize(item, info?.UserAddresses ?? [])))
        {
            throw new GroupwareRefusedException(ProblemCodes.PermissionDenied, "Only the organiser can end this series.");
        }
    }

    private static void CheckFloating(CalendarDto calendar, Model.EventTime time, string pointer)
    {
        if (time.Kind == Model.TimeKind.Floating && !calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes))
        {
            throw GroupwareRefusedException.Invalid(pointer, "This calendar needs a time zone.");
        }
    }

    private static bool IsFirst(Model.ParsedCalendarObject content, string key) =>
        content.Main?.AnchorStart is { } start && Model.OccurrenceKey.Format(start) == key;

    private static Model.Participant ToOrganizer(CalendarDto calendar, GroupwareAccountDto account, string? name) =>
        calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.Attendees) && account.OrganizerAddress is { } address
            ? new(address, name, null)
            : throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "Nobody can be invited from this calendar.");

    private async Task<string?> FindNameAsync(PrincipalScope scope, AccountId id, CancellationToken cancellationToken) =>
        (await accounts.ListAsync(scope, cancellationToken)).First(account => account.Id == id).DisplayName;

    private async Task<CalendarDto> FindCalendarAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(calendar => calendar.Id.Value == id) ?? throw new ResourceNotFoundException("calendar");

    public async Task<MessageFile> OpenFileAsync(PrincipalScope scope, Guid id, string fileId, CancellationToken cancellationToken) =>
        parser.ReadAttachment((await FindAsync(scope, id, cancellationToken)).Raw, fileId) is { } file
            ? new(new MemoryStream(file.Content), FileNames.Clean(file.Name ?? "file")) : throw new ResourceNotFoundException("file");

    public async Task<MessageFile> CopyAsync(PrincipalScope scope, Guid id, string? occurrenceKey, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        var title = objects.Parse(item.Raw).Events.FirstOrDefault()?.Title ?? "";
        try
        {
            var text = editor.CreateCopy(item.Raw, occurrenceKey, new(Instant.FromDateTimeOffset(clock.GetUtcNow()), []));
            return new(new MemoryStream(Encoding.UTF8.GetBytes(text)), FileNames.Clean($"{(string.IsNullOrWhiteSpace(title) ? "event" : title)}.ics"));
        }
        catch (Model.CalendarEditException)
        {
            throw new ResourceNotFoundException("occurrence");
        }
    }

    private async Task<CalendarObjectDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await items.FindAsync(scope, new(id), cancellationToken) is { IsTask: false } item ? item : throw new ResourceNotFoundException("event");
}
