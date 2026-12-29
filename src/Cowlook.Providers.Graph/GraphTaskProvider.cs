using System.Net.Http;
using System.Text.Json.Nodes;
using Cowlook.Core.Calendar;
using Cowlook.Core.Providers;
using NodaTime;
using TaskStep = Cowlook.Contracts.TaskStep;

namespace Cowlook.Providers.Graph;

/// <summary>
/// The lists of Microsoft To Do (architecture/13, 0). A task that repeats is one task at a time there: whoever completes it finds the next one
/// in the list, made by the service.
/// </summary>
internal sealed class GraphTaskProvider(GraphClient client, string address, ICalendarObjectParser parser, ITimeZoneCatalog zones) : ICalendarProvider
{
    private const string Lists = "me/todo/lists";
    private const string WithSteps = "$expand=checklistItems";

    /// <summary>The flagged messages. cowlook shows those of every mailbox itself.</summary>
    private const string FlaggedMail = "flaggedEmails";
    private readonly GraphCollection _lists = new(client, "/lists/", VersionOf);
    private readonly TaskReader _reader = new(zones);

    public bool Owns(string key) => _lists.Owns(key);

    public Task<CalendarBackEndInfo> GetInfoAsync(CancellationToken cancellationToken) => Task.FromResult(new CalendarBackEndInfo(
        new(SchedulingMode.Server, SchedulingMode.Server), InboundScheduling.BackEnd, [address], [address], CanCreateCalendars: true));

    public async Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken cancellationToken)
    {
        var lists = new List<RemoteCalendar>();
        await foreach (var item in client.ListAsync(Lists, cancellationToken))
        {
            if ((string?)item["wellknownListName"] != FlaggedMail)
            {
                lists.Add(ReadList(item));
            }
        }

        return lists;
    }

    public async Task<RemoteCalendar> CreateCalendarAsync(NewCalendar calendar, CancellationToken cancellationToken) =>
        ReadList(await _lists.WriteAsync(HttpMethod.Post, Lists, new() { ["displayName"] = calendar.Name }, cancellationToken));

    public async Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken cancellationToken) => ReadList(patch.Name is { } name
        ? await _lists.WriteAsync(HttpMethod.Patch, PathOf(calendarKey), new() { ["displayName"] = name }, cancellationToken)
        : await client.GetAsync(PathOf(calendarKey), cancellationToken));

    public Task DeleteCalendarAsync(string calendarKey, CancellationToken cancellationToken) => _lists.DeleteAsync(PathOf(calendarKey), cancellationToken);

    /// <summary>The first synchronisation reads everything in the same few requests.</summary>
    public Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey, Interval window, CalendarContents contents, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<RemoteObject>>([]);

    public IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken cancellationToken) => _lists.SyncAsync(request,
        TasksOf(request.CollectionKey), $"{WithSteps}&$top=100", "$top=100",
        async (item, isWhole) => isWhole ? item : await FindAsync(request.CollectionKey, GraphCollection.IdOf(item), cancellationToken), Read, cancellationToken);

    public Task<ObjectFetchResult> FetchAsync(string collectionKey, IReadOnlyCollection<string> keys, CancellationToken cancellationToken) =>
        _lists.FetchAsync(keys, id => FindAsync(collectionKey, id, cancellationToken), Read);

    public async Task<WriteResult> CreateAsync(NewObject item, CancellationToken cancellationToken)
    {
        var content = parser.Parse(item.Raw, ParseLimits.Stored);
        var task = MainOf(content);
        CheckOccurrences(content, task);
        var body = TaskWriter.Write(task);
        foreach (var name in body.Where(member => member.Value is null).Select(member => member.Key).ToArray())
        {
            body.Remove(name);
        }

        var (made, isKnown) = await _lists.CreateOnceAsync(TasksOf(item.CollectionKey), item.Name, body, cancellationToken);
        var id = GraphCollection.IdOf(made);
        if (!isKnown || await FindAsync(item.CollectionKey, id, cancellationToken) is { } known && TaskReader.ReadSteps(known).Count == 0)
        {
            await ChangeStepsAsync(item.CollectionKey, id, [], TaskNotes.Split(task.Description).Steps, cancellationToken);
        }

        return await FindAsync(item.CollectionKey, id, cancellationToken) is { } stored ? new(WriteOutcome.Applied, Read(item.CollectionKey, stored)) : new(WriteOutcome.Gone, null);
    }

    public async Task<WriteResult> UpdateAsync(RemoteObject item, CancellationToken cancellationToken)
    {
        var (list, id) = _lists.Split(item.Key);
        if (await FindAsync(list, id, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        var stored = Read(list, current);
        if (stored.Version != item.Version)
        {
            return new(WriteOutcome.Conflict, stored);
        }

        var after = parser.Parse(item.Raw, ParseLimits.Stored);
        var (old, now) = (MainOf(parser.Parse(stored.Raw, ParseLimits.Stored)), MainOf(after));
        var isDone = CheckOccurrences(after, now);

        // The steps first: a completed task that repeats takes them along into the next one.
        var steps = (current["checklistItems"] as JsonArray ?? []).OfType<JsonObject>().Where(step => !string.IsNullOrWhiteSpace((string?)step["displayName"])).ToArray();
        await ChangeStepsAsync(list, id, steps, TaskNotes.Split(now.Description).Steps, cancellationToken);
        var patch = TaskWriter.Compare(old, now);
        if (isDone)
        {
            patch["status"] = "completed";
        }

        if (patch.Count != 0)
        {
            await _lists.WriteAsync(HttpMethod.Patch, $"{TasksOf(list)}/{Uri.EscapeDataString(id)}", patch, cancellationToken);
        }

        return await FindAsync(list, id, cancellationToken) is { } changed ? new(WriteOutcome.Applied, Read(list, changed)) : new(WriteOutcome.Gone, null);
    }

    public Task<WriteResult> MoveAsync(RemoteObject item, string targetCollectionKey, CancellationToken cancellationToken) =>
        throw new ProviderException(ProviderErrorKind.NotSupported, "The service moves no tasks from one list to another.");

    public async Task<WriteResult> DeleteAsync(string key, string version, CancellationToken cancellationToken)
    {
        var (list, id) = _lists.Split(key);
        if (await FindAsync(list, id, cancellationToken) is not { } current)
        {
            return new(WriteOutcome.Gone, null);
        }

        if (VersionOf(current) != version)
        {
            return new(WriteOutcome.Conflict, Read(list, current));
        }

        await _lists.DeleteAsync($"{TasksOf(list)}/{Uri.EscapeDataString(id)}", cancellationToken);
        return new(WriteOutcome.Applied, null);
    }

    /// <summary>
    /// The service has no order of its own for steps, so the existing ones take over the texts in the order wanted. Those at the beginning, and
    /// with fewer steps than before those at the end, stay as they are if nothing about them has changed.
    /// </summary>
    private async Task ChangeStepsAsync(string list, string task, JsonObject[] before, IReadOnlyList<TaskStep> after, CancellationToken cancellationToken)
    {
        var path = $"{TasksOf(list)}/{Uri.EscapeDataString(task)}/checklistItems";
        var first = 0;
        while (first < before.Length && first < after.Count && IsSame(before[first], after[first]))
        {
            first++;
        }

        var last = 0;
        while (after.Count < before.Length && last < after.Count - first && IsSame(before[^(last + 1)], after[^(last + 1)]))
        {
            last++;
        }

        var (old, now) = (before[first..^last], after.Skip(first).Take(after.Count - first - last).ToArray());
        for (var index = 0; index < Math.Max(old.Length, now.Length); index++)
        {
            if (index >= now.Length)
            {
                await _lists.DeleteAsync($"{path}/{Uri.EscapeDataString(GraphCollection.IdOf(old[index]))}", cancellationToken);
            }
            else if (index >= old.Length)
            {
                await _lists.WriteAsync(HttpMethod.Post, path, Write(now[index]), cancellationToken);
            }
            else if (!IsSame(old[index], now[index]))
            {
                await _lists.WriteAsync(HttpMethod.Patch, $"{path}/{Uri.EscapeDataString(GraphCollection.IdOf(old[index]))}", Write(now[index]), cancellationToken);
            }
        }

        static bool IsSame(JsonObject step, TaskStep wanted) => ((string?)step["displayName"])?.Trim() == wanted.Title && ((bool?)step["isChecked"] == true) == wanted.IsCompleted;

        static JsonObject Write(TaskStep step) => new() { ["displayName"] = step.Title, ["isChecked"] = step.IsCompleted };
    }

    /// <summary>Only the next one of a repeating task can be done, because the others do not exist yet.</summary>
    /// <returns>Whether it is done.</returns>
    private static bool CheckOccurrences(ParsedCalendarObject content, CalendarTask main)
    {
        var changed = content.Tasks.Where(task => task.RecurrenceId is not null).ToArray();
        if (changed.Length == 0 && main.Recurrence is not { ExcludedDates.Count: > 0 })
        {
            return false;
        }

        return changed is [{ IsCompleted: true } done] && main.Recurrence is { ExcludedDates.Count: 0 } && done.OccurrenceKey == OccurrenceKey.Format(main.AnchorStart!)
            ? true : throw new ProviderException(ProviderErrorKind.NotSupported, "The service knows only the next one of a repeating task.");
    }

    private Task<JsonObject?> FindAsync(string list, string id, CancellationToken cancellationToken) => _lists.FindAsync($"{TasksOf(list)}/{Uri.EscapeDataString(id)}?{WithSteps}", cancellationToken);

    private RemoteCalendar ReadList(JsonObject item)
    {
        var isMine = (bool?)item["isOwner"] != false;
        var capabilities = CalendarCapabilities.WriteEvents | CalendarCapabilities.Categories | CalendarCapabilities.RollingTasks
            | (isMine && (string?)item["wellknownListName"] is null or "none" ? CalendarCapabilities.ManageCalendar : 0);
        return new(_lists.KeyOf(GraphCollection.IdOf(item)), (string?)item["displayName"] ?? "", null, null, isMine ? address : null, isMine ? CalendarAccess.Owner : CalendarAccess.ReadWrite,
            isMine ? CalendarKind.Own : CalendarKind.SharedWithMe, CalendarContents.Tasks, capabilities, new(MaxReminders: 1, null, null), ChangeMarker: null);
    }

    private RemoteObject Read(string list, JsonObject item) => new(list + GraphCollection.IdOf(item), VersionOf(item), PayloadFormat.ICalendar, _reader.Read(item));

    private static CalendarTask MainOf(ParsedCalendarObject content) => content.Main as CalendarTask
        ?? throw new ProviderException(ProviderErrorKind.NotSupported, "The list takes tasks only.");

    private static string? VersionOf(JsonObject item) => (string?)item["@odata.etag"] ?? (string?)item["lastModifiedDateTime"];

    private string PathOf(string key) => $"{Lists}/{_lists.AddressOf(key)}";

    private string TasksOf(string key) => $"{PathOf(key)}/tasks";
}
