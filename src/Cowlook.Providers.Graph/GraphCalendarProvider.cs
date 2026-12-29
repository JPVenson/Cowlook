using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;

namespace Cowlook.Providers.Graph;

/// <summary>
/// The calendars of an account at Microsoft Graph (architecture/13, 6.7). Exchange sends invitations and enters answers by itself. A key is
/// the one of its calendar followed by the one of the event, as with every other calendar server.
/// </summary>
internal sealed class GraphCalendarProvider(GraphClient client, string address, ICalendarObjectParser parser, ITimeZoneCatalog zones) : ICalendarProvider
{
    private const string Prefix = "/calendars/";
    private const string Fields = "id,changeKey,type,iCalUId,subject,body,start,end,originalStart,originalStartTimeZone,isAllDay,isCancelled,isOrganizer,organizer,attendees,responseStatus,"
        + "location,showAs,sensitivity,categories,isReminderOn,reminderMinutesBeforeStart,recurrence,onlineMeeting,createdDateTime,lastModifiedDateTime";
    private const string SeriesFields = $"{Fields},cancelledOccurrences,exceptionOccurrences&$expand=exceptionOccurrences";
    private const int BatchSize = 50;

    /// <summary>So many entries that are missing in a list are asked for one by one, because a list can shift while its pages are read.</summary>
    private const int MostChecked = 20;

    /// <summary>What cowlook compares are the versions of all entries, so there is nothing to remember.</summary>
    private static readonly SyncCheckpoint Compared = new("graph", 1, "");
    private readonly EventReader _reader = new(address, zones);
    private readonly EventWriter _writer = new(zones);

    public Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) => Task.FromResult(new CalendarBackEndInfo(
        new(SchedulingMode.Server, SchedulingMode.Server), InboundScheduling.BackEnd, [address], [address], CanCreateCalendars: true));

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        var calendars = new List<RemoteCalendar>();
        await foreach (var item in client.ListAsync("me/calendars?$select=id,name,hexColor,canEdit,isDefaultCalendar,isRemovable,owner&$top=100", cancellationToken))
        {
            calendars.Add(ReadCalendar(item));
        }

        return calendars;
    }

    public async Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken)
    {
        if (!calendar.Contents.HasFlag(CalendarContents.Events))
        {
            throw new ProviderException(ProviderErrorKind.NotSupported, "Task lists are kept elsewhere there.");
        }

        return ReadCalendar(await WriteAsync(HttpMethod.Post, "me/calendars", new() { ["name"] = calendar.Name }, cancellationToken));
    }

    public async Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) =>
        ReadCalendar(patch.Name is { } name
            ? await WriteAsync(HttpMethod.Patch, PathOf(calendarKey), new() { ["name"] = name }, cancellationToken)
            : await client.GetAsync(PathOf(calendarKey), cancellationToken));

    public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => DeleteAsync(PathOf(calendarKey), cancellationToken);

    /// <summary>The first synchronisation reads everything in the same few requests, so nothing is gained by asking for a part of it before.</summary>
    public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteObject>>([]);

    public async IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var known = new Dictionary<string, string?>(StringComparer.Ordinal);
        await foreach (var version in request.Cache.ReadAsync(cancellationToken))
        {
            known[version.Key] = version.Version;
        }

        var (isFirst, listed, ready) = (known.Count == 0, new HashSet<string>(StringComparer.Ordinal), new List<RemoteObject>());
        await foreach (var item in client.ListAsync($"{PathOf(request.CollectionKey)}/events?$select={(isFirst ? Fields : "id,changeKey,type")}&$top={(isFirst ? BatchSize : 500)}", cancellationToken))
        {
            var key = request.CollectionKey + IdOf(item);
            listed.Add(key);
            if (known.TryGetValue(key, out var version) && version == VersionOf(item))
            {
                continue;
            }

            var isSeries = IsSeries(item);
            if ((isFirst && !isSeries ? item : await FindAsync(IdOf(item), isSeries, cancellationToken)) is { } complete && TryRead(request.CollectionKey, complete) is { } found)
            {
                ready.Add(found);
            }

            if (ready.Count == BatchSize)
            {
                yield return new([.. ready], [], null);
                ready.Clear();
            }
        }

        var missing = known.Keys.Where(key => !listed.Contains(key)).ToList();
        if (missing.Count <= MostChecked)
        {
            foreach (var key in missing.ToArray())
            {
                var (status, _) = await client.SendAsync(HttpMethod.Get, $"{PathOf(request.CollectionKey)}/events/{Uri.EscapeDataString(SplitKey(key).Id)}?$select=id", null, cancellationToken);
                if (status == HttpStatusCode.OK)
                {
                    missing.Remove(key);
                }
            }
        }

        yield return new([.. ready], missing, Compared);
    }

    public async Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        var (found, missing) = (new List<RemoteObject>(), new List<string>());
        foreach (var key in keys)
        {
            if (await FindAsync(SplitKey(key).Id, null, cancellationToken) is { } item)
            {
                found.Add(Read(collectionKey, item));
            }
            else
            {
                missing.Add(key);
            }
        }

        return new(found, missing);
    }

    public async Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken)
    {
        var content = parser.Parse(item.Raw, ParseLimits.Stored);
        var main = MainOf(content);
        if (main.Organizer is { } organizer && !IsMe(organizer.Address))
        {
            return await AnswerAsync(item.CollectionKey, main, cancellationToken);
        }

        var body = _writer.Write(main);

        // A repeated request is recognised by it, so that nothing is made twice after a lost answer.
        body["transactionId"] = item.Name;
        var (status, answer) = await client.SendAsync(HttpMethod.Post, $"{PathOf(item.CollectionKey)}/events", body, cancellationToken);
        if (status == HttpStatusCode.Conflict)
        {
            return new(WriteOutcome.AlreadyExists, null);
        }

        if (status != HttpStatusCode.Created || answer is null)
        {
            throw GraphClient.Explain(status, answer, null);
        }

        var made = Read(item.CollectionKey, answer);
        if (IsSeries(answer))
        {
            await ChangeOccurrencesAsync(answer, parser.Parse(made.Raw, ParseLimits.Stored), content, isMine: true, cancellationToken);
            made = await FindAsync(IdOf(answer), true, cancellationToken) is { } complete ? Read(item.CollectionKey, complete) : made;
        }

        return new(WriteOutcome.Applied, made);
    }

    public async Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken)
    {
        var (calendarKey, id) = SplitKey(item.Key);
        if (await FindAsync(id, null, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        var stored = Read(calendarKey, current);
        if (stored.Version != item.Version)
        {
            return new(WriteOutcome.Conflict, stored);
        }

        var (before, after) = (parser.Parse(stored.Raw, ParseLimits.Stored), parser.Parse(item.Raw, ParseLimits.Stored));
        var (old, now, isMine) = (MainOf(before), MainOf(after), (bool?)current["isOrganizer"] != false);
        if (!isMine && ResponseOf(now) is { } response && response != ResponseOf(old))
        {
            await RespondAsync(id, response, cancellationToken);
            if (response == ResponseStatus.Declined && await FindAsync(id, null, cancellationToken) is null)
            {
                // The service takes a declined meeting out of the calendar. The next synchronisation does the same here.
                return new(WriteOutcome.Applied, item);
            }
        }

        if (_writer.Compare(old, now, isMine) is { Count: > 0 } patch)
        {
            await WriteAsync(HttpMethod.Patch, PathOfEvent(id), patch, cancellationToken);
        }

        if (now.Recurrence is not null && old.Recurrence is not null)
        {
            await ChangeOccurrencesAsync(current, before, after, isMine, cancellationToken);
        }

        return await FindAsync(id, null, cancellationToken) is { } changed ? new(WriteOutcome.Applied, Read(calendarKey, changed)) : new(WriteOutcome.Gone, null);
    }

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) =>
        throw new ProviderException(ProviderErrorKind.NotSupported, "The service moves no events from one calendar to another.");

    public async Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken)
    {
        var (calendarKey, id) = SplitKey(key);
        if (await FindAsync(id, null, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        if (VersionOf(current) != version)
        {
            return new(WriteOutcome.Conflict, Read(calendarKey, current));
        }

        await DeleteAsync(PathOfEvent(id), cancellationToken);
        return new(WriteOutcome.Applied, null);
    }

    /// <summary>
    /// The service enters an invitation by itself as soon as the message arrives. Whoever made it a second time would invite everybody again
    /// in the name of the reader.
    /// </summary>
    private async Task<WriteResult> AnswerAsync(string calendarKey, CalendarEvent invitation, CancellationToken cancellationToken)
    {
        var filter = Uri.EscapeDataString($"iCalUId eq '{invitation.Uid.Replace("'", "''", StringComparison.Ordinal)}'");
        await foreach (var item in client.ListAsync($"{PathOf(calendarKey)}/events?$filter={filter}&$select=id,type", cancellationToken))
        {
            if (ResponseOf(invitation) is { } response and not ResponseStatus.NeedsAction)
            {
                await RespondAsync(IdOf(item), response, cancellationToken);
            }

            if (await FindAsync(IdOf(item), IsSeries(item), cancellationToken) is { } found)
            {
                return new(WriteOutcome.Applied, Read(calendarKey, found));
            }
        }

        throw new ProviderException(ProviderErrorKind.Transient, "The service has not entered the invitation yet.");
    }

    private async Task ChangeOccurrencesAsync(JsonObject series, ParsedCalendarObject before, ParsedCalendarObject after, bool isMine, CancellationToken cancellationToken)
    {
        var (old, now) = (MainOf(before), MainOf(after));
        var gone = old.Recurrence!.ExcludedDates.Select(date => OccurrenceKey.Format(OccurrenceKey.Align(date, old.Start))).ToHashSet(StringComparer.Ordinal);
        foreach (var date in now.Recurrence!.ExcludedDates.Select(date => OccurrenceKey.Align(date, now.Start)).Where(date => !gone.Contains(OccurrenceKey.Format(date))))
        {
            if (await FindOccurrenceAsync(series, date, cancellationToken) is { } id)
            {
                await DeleteAsync(PathOfEvent(id), cancellationToken);
            }
        }

        var known = before.Events.Where(item => item.RecurrenceId is not null).ToDictionary(item => item.OccurrenceKey ?? "", StringComparer.Ordinal);
        foreach (var item in after.Events.Where(item => item.RecurrenceId is not null))
        {
            var original = OccurrenceKey.Align(item.RecurrenceId!, now.Start);
            var plain = known.GetValueOrDefault(item.OccurrenceKey ?? "") ?? now with { RecurrenceId = original, Recurrence = null, Start = original, End = EndOf(now, original) };
            var patch = _writer.Compare(plain, item, isMine);
            var response = !isMine && ResponseOf(item) is { } given && given != ResponseOf(plain) ? given : (ResponseStatus?)null;
            if ((patch.Count == 0 && response is null) || await FindOccurrenceAsync(series, original, cancellationToken) is not { } id)
            {
                continue;
            }

            if (response is { } answer)
            {
                await RespondAsync(id, answer, cancellationToken);
            }

            if (patch.Count != 0 && response != ResponseStatus.Declined)
            {
                await WriteAsync(HttpMethod.Patch, PathOfEvent(id), patch, cancellationToken);
            }
        }
    }

    private async Task<string?> FindOccurrenceAsync(JsonObject series, EventTime original, CancellationToken cancellationToken)
    {
        // One that was moved can be anywhere by now, so the list of changed ones comes first.
        var key = OccurrenceKey.Format(original);
        var changed = (series["exceptionOccurrences"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(IsIt);
        if (changed is not null)
        {
            return IdOf(changed);
        }

        var (from, to) = (original.CoarseInstant - Duration.FromDays(1), original.CoarseInstant + Duration.FromDays(2));
        await foreach (var item in client.ListAsync(string.Create(CultureInfo.InvariantCulture, $"{PathOfEvent(IdOf(series))}/instances?startDateTime={from}&endDateTime={to}&$select=id,type,start,end,originalStart,originalStartTimeZone,isAllDay&$top=100"), cancellationToken))
        {
            if (IsIt(item))
            {
                return IdOf(item);
            }
        }

        return null;

        bool IsIt(JsonObject item) => EventReader.ReadOriginalStart(item, original) is { } start && OccurrenceKey.Format(start) == key;
    }

    /// <param name="isSeries">Null if it is not known.</param>
    /// <returns>Null if it is gone.</returns>
    private async Task<JsonObject?> FindAsync(string id, bool? isSeries, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(HttpMethod.Get, $"{PathOfEvent(id)}?$select={(isSeries == true ? SeriesFields : Fields)}", null, cancellationToken);
        return status == HttpStatusCode.NotFound ? null
            : status != HttpStatusCode.OK || answer is null ? throw GraphClient.Explain(status, answer, null)
            : isSeries is null && IsSeries(answer) ? await FindAsync(id, true, cancellationToken) : answer;
    }

    private async Task<JsonObject> WriteAsync(HttpMethod method, string path, JsonObject body, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(method, path, body, cancellationToken);
        return status is HttpStatusCode.OK or HttpStatusCode.Created && answer is not null ? answer : throw GraphClient.Explain(status, answer, null);
    }

    private async Task DeleteAsync(string path, CancellationToken cancellationToken)
    {
        var (status, answer) = await client.SendAsync(HttpMethod.Delete, path, null, cancellationToken);
        if (status is not (HttpStatusCode.NoContent or HttpStatusCode.OK or HttpStatusCode.NotFound))
        {
            throw GraphClient.Explain(status, answer, null);
        }
    }

    private async Task RespondAsync(string id, ResponseStatus response, CancellationToken cancellationToken)
    {
        var action = response switch { ResponseStatus.Accepted => "accept", ResponseStatus.Tentative => "tentativelyAccept", ResponseStatus.Declined => "decline", _ => null };
        if (action is null)
        {
            return;
        }

        var (status, answer) = await client.SendAsync(HttpMethod.Post, $"{PathOfEvent(id)}/{action}", new() { ["sendResponse"] = true }, cancellationToken);
        if ((int)status >= 300)
        {
            throw GraphClient.Explain(status, answer, null);
        }
    }

    private RemoteCalendar ReadCalendar(JsonObject item)
    {
        var owner = (string?)(item["owner"] as JsonObject)?["address"];
        var isMine = string.IsNullOrEmpty(owner) || IsMe(owner);
        var canEdit = (bool?)item["canEdit"] == true;
        var color = (string?)item["hexColor"];
        var capabilities = !canEdit ? CalendarCapabilities.None
            : CalendarCapabilities.WriteEvents | CalendarCapabilities.Classification | CalendarCapabilities.Categories | CalendarCapabilities.ShowAsExtended
                | (isMine ? CalendarCapabilities.Attendees : 0) | (isMine && (bool?)item["isRemovable"] != false && (bool?)item["isDefaultCalendar"] != true ? CalendarCapabilities.ManageCalendar : 0);
        return new(Prefix + IdOf(item) + "/", (string?)item["name"] ?? "", null, color is { Length: 7 } ? color : null, isMine ? address : owner,
            !canEdit ? CalendarAccess.ReadOnly : isMine ? CalendarAccess.Owner : CalendarAccess.ReadWrite, isMine ? CalendarKind.Own : CalendarKind.SharedWithMe,
            CalendarContents.Events, capabilities, new(MaxReminders: 1, null, MaxAttendees: 500), ChangeMarker: null);
    }

    private RemoteObject Read(string calendarKey, JsonObject item) => new(calendarKey + IdOf(item), VersionOf(item), PayloadFormat.ICalendar, _reader.Read(item));

    /// <returns>Null for an entry nobody can make sense of. The others go on.</returns>
    private RemoteObject? TryRead(string calendarKey, JsonObject item)
    {
        try
        {
            return Read(calendarKey, item);
        }
        catch (ProviderException exception) when (exception.Kind == ProviderErrorKind.ProtocolViolation)
        {
            return null;
        }
    }

    private bool IsMe(string other) => other.Equals(address, StringComparison.OrdinalIgnoreCase);

    private ResponseStatus? ResponseOf(CalendarEvent item) => item.Attendees.FirstOrDefault(attendee => IsMe(attendee.Address))?.Response;

    private static EventTime EndOf(CalendarEvent series, EventTime start) => start.Kind == TimeKind.Date
        ? EventTime.AllDay(start.Date.PlusDays(Period.DaysBetween(series.Start.Date, series.End.Date)))
        : start.WithInstant(start.CoarseInstant + (series.End.CoarseInstant - series.Start.CoarseInstant));

    private static CalendarEvent MainOf(ParsedCalendarObject content) => content.Main as CalendarEvent
        ?? throw new ProviderException(ProviderErrorKind.NotSupported, "The service takes events only.");

    private static bool IsSeries(JsonObject item) => (string?)item["type"] == "seriesMaster";

    private static string IdOf(JsonObject item) => (string?)item["id"] ?? throw new ProviderException(ProviderErrorKind.ProtocolViolation, "Something has no id.");

    private static string? VersionOf(JsonObject item) => (string?)item["changeKey"];

    private static string PathOfEvent(string id) => $"me/events/{Uri.EscapeDataString(id)}";

    private static string PathOf(string calendarKey) => calendarKey.StartsWith(Prefix, StringComparison.Ordinal) && calendarKey.EndsWith('/')
        ? $"me/calendars/{Uri.EscapeDataString(calendarKey[Prefix.Length..^1])}" : throw new ProviderException(ProviderErrorKind.NotFound, "The calendar does not belong to this account.");

    private static (string CalendarKey, string Id) SplitKey(string key) => key.LastIndexOf('/') is > 0 and var end && end < key.Length - 1
        ? (key[..(end + 1)], key[(end + 1)..]) : throw new ProviderException(ProviderErrorKind.NotFound, "The event does not belong to this account.");
}
