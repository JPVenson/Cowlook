using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class TaskService(
    ICalendarRepository calendars, ICalendarItemRepository items, GroupwareStore store, CalendarObjectWriter writer, ObjectIndexer objects,
    Model.ICalendarObjectEditor editor, TimeProvider clock) : ITaskService
{
    private static readonly string[] Views = ["myDay", "important", "planned", "assigned", "all"];
    private static readonly string[] Clearable = ["start", "due", "recurrence", "myDay", "sortOrder"];

    public async Task<TaskListResponse> ListListsAsync(PrincipalScope scope, DateOnly today, CancellationToken cancellationToken)
    {
        var lists = await ListCalendarsAsync(scope, cancellationToken);
        var open = (await items.ListTasksAsync(scope, [.. lists.Select(list => list.Id)], cancellationToken)).Where(IsOpen).ToList();
        var counts = open.CountBy(task => task.CalendarId).ToDictionary();
        return new([.. lists.Select(list => new TaskListSummary(list.Id.Value, list.AccountId.Value, list.Name, list.Preference.Color,
                list.Listed.Kind == Model.CalendarKind.Own ? null : list.Listed.OwnerAddress, list.Preference.IsDefaultTaskList,
                list.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.WriteEvents), list.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.ManageCalendar),
                counts.GetValueOrDefault(list.Id), list.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.Sharing), list.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.Unsubscribe)))],
            Views.ToDictionary(view => view, view => open.Count(task => IsIn(task, view, today))));
    }

    public async Task<TaskWindow> QueryAsync(PrincipalScope scope, TaskQuery query, CancellationToken cancellationToken)
    {
        var lists = await ListCalendarsAsync(scope, cancellationToken);
        if (query.CalendarIds is { } wanted && wanted.Any(id => lists.All(list => list.Id.Value != id)))
        {
            throw new ResourceNotFoundException("task list");
        }

        var chosen = lists.Where(list => query.CalendarIds?.Contains(list.Id.Value) ?? true).ToDictionary(list => list.Id);
        var words = SearchText.ToWords(query.Text) ?? [];
        var tasks = (await items.ListTasksAsync(scope, chosen.Keys, cancellationToken))
            .Where(task => query.Status == "any" || IsOpen(task) == (query.Status == "open"))
            .Where(task => IsIn(task, query.View, query.Today) && words.All(word => task.Summary.Task!.SearchText.Contains(word, StringComparison.Ordinal))).ToList();
        var ordered = Order(tasks, query);
        return new([.. ordered.Skip(query.Position).Take(query.Limit).Select(task => task.ToSummary(chosen[task.CalendarId]))], tasks.Count,
            tasks.Count(task => !IsOpen(task)), query.Position, [.. chosen.Values.Where(list => list.ComparedAt is null).Select(list => list.Id.Value)]);
    }

    public async Task<TaskDetail> GetAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await DescribeAsync(calendars, items, scope, await FindAsync(scope, id, cancellationToken), cancellationToken);

    public async Task<TaskDetail> CreateAsync(PrincipalScope scope, TaskCreateRequest request, CancellationToken cancellationToken)
    {
        var calendar = (await ListCalendarsAsync(scope, cancellationToken)).FirstOrDefault(list => list.Id.Value == request.CalendarId) ?? throw new ResourceNotFoundException("task list");
        if (await items.FindAsync(scope, new(request.Id), cancellationToken) is { } existing)
        {
            // Sent once more after a lost answer.
            return existing.IsTask ? await DescribeAsync(calendars, items, scope, existing, cancellationToken) : throw new GroupwareRefusedException(ProblemCodes.AlreadyExists);
        }

        var draft = request.Task;
        var (start, due) = (ToTime(draft.Start, calendar, "/task/start"), ToTime(draft.Due, calendar, "/task/due"));
        CheckOrder(start, due, "/task/due");
        var recurrence = draft.Recurrence is { } repeat ? GroupwareInput.ToRecurrence(repeat, "/task/recurrence") : null;
        if (recurrence is not null && start is null && due is null)
        {
            throw GroupwareRefusedException.Invalid("/task/recurrence", "A task that repeats needs a due time or a start.");
        }

        var reminders = ToReminders(draft.Reminders ?? [], due is not null, start is not null, "/task/reminders");
        var account = new AccountScope(scope.PrincipalId, calendar.AccountId);
        var stored = await writer.CreateAsync(account, calendar, new(request.Id), "/task", (context, _) => editor.CreateTask(new()
        {
            Uid = request.Id.ToString("D"),
            Title = draft.Title.Trim(),
            Description = TaskNotes.Join(draft.Notes, draft.Steps ?? []),
            Start = start,
            Due = due,
            Priority = GroupwareInput.ToPriority(draft.Importance),
            Categories = draft.Categories ?? [],
            Reminders = reminders,
            Recurrence = recurrence
        }, context), cancellationToken);
        if (draft.MyDay is not null || draft.SortOrder is not null)
        {
            await SetPreferenceAsync(account, stored, draft.MyDay, draft.SortOrder, cancellationToken);
        }

        return await DescribeAsync(calendars, items, scope, stored, cancellationToken);
    }

    public async Task<TaskDetail> ChangeAsync(PrincipalScope scope, Guid id, TaskChangeRequest request, string? ifMatch, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        var calendar = (await calendars.ListAsync(scope, cancellationToken)).Single(list => list.Id == item.CalendarId);
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        var clear = request.Clear ?? [];
        if (clear.Any(name => !Clearable.Contains(name)))
        {
            throw GroupwareRefusedException.Invalid("/clear", $"Only {string.Join(", ", Clearable)} can be cleared.");
        }

        var main = objects.Parse(item.Raw).Tasks.FirstOrDefault(task => task.RecurrenceId is null);
        var (start, due) = (ToTime(request.Start, calendar, "/start"), ToTime(request.Due, calendar, "/due"));
        var (newStart, newDue) = (clear.Contains("start") ? null : start ?? main?.Start, clear.Contains("due") ? null : due ?? main?.Due);
        if (request.Due is not null && request.Start is null && main?.Start is { } old && !clear.Contains("start") && !IsOrdered(old, newDue!))
        {
            // Whoever moves only the due date of a task means the task. A start behind it makes no sense any more.
            (newStart, clear) = (null, [.. clear, "start"]);
        }

        CheckOrder(newStart, newDue, "/due");
        var isRescheduled = request.Start is not null || request.Due is not null || clear.Contains("start") || clear.Contains("due");
        if (newStart is null && newDue is null && main?.Recurrence is not null && request.Recurrence is null && isRescheduled)
        {
            clear = [.. clear, "recurrence"];
        }

        var patch = new Model.TaskPatch
        {
            Title = GroupwareInput.ToChange(request.Title?.Trim()),
            Start = GroupwareInput.ChangeIf(clear.Contains("start") || start is not null, clear.Contains("start") ? null : start),
            Due = GroupwareInput.ChangeIf(clear.Contains("due") || due is not null, clear.Contains("due") ? null : due),
            Status = request.Status is { } status ? GroupwareInput.ToValue<Model.TaskProgress>(status) : null,
            Priority = request.Importance is { } importance && importance != GroupwareMapping.ToImportance(main?.Priority ?? 0) ? GroupwareInput.ToPriority(importance) : null,
            Reminders = request.Reminders is { } reminders ? ToReminders(reminders, newDue is not null, newStart is not null, "/reminders") : null,
            Categories = request.Categories,
            Recurrence = GroupwareInput.ChangeIf(clear.Contains("recurrence") || request.Recurrence is not null,
                clear.Contains("recurrence") || request.Recurrence is not { } recurrence ? null : GroupwareInput.ToRecurrence(recurrence, "/recurrence"))
        };
        var hasText = request.Notes is not null || request.Steps is not null;
        if (patch != new Model.TaskPatch() || hasText)
        {
            item = await writer.UpdateAsync(account, item.Id, ifMatch, DateTimeZone.Utc, (raw, context) =>
            {
                var complete = patch;
                if (hasText)
                {
                    // Notes and steps share one field, so the part that stays comes from what is stored now.
                    var (notes, steps) = TaskNotes.Split(objects.Parse(raw).Tasks.FirstOrDefault(task => task.RecurrenceId is null)?.Description);
                    complete = patch with { Description = new Model.Change<string?>(TaskNotes.Join(request.Notes ?? notes, request.Steps ?? steps)) };
                }

                return CalendarObjectWriter.Edit(() => editor.UpdateTask(raw, complete, GroupwareInput.ToValue<Model.ExceptionHandling>(request.Exceptions), context), "");
            }, (before, after) => EventComparison.ConcernsSame(hasText ? patch with { Description = new Model.Change<string?>(null) } : patch, MainOf(before), MainOf(after)),
                (services, current) => DescribeCurrentAsync(services, scope, current), cancellationToken) ?? throw new ResourceNotFoundException("task");
        }

        if (request.MyDay is not null || request.SortOrder is not null || clear.Contains("myDay") || clear.Contains("sortOrder"))
        {
            var known = (await items.ListTasksAsync(scope, [item.CalendarId], cancellationToken)).FirstOrDefault(task => task.Id == item.Id);
            await SetPreferenceAsync(account, item, clear.Contains("myDay") ? null : request.MyDay ?? known?.MyDay,
                clear.Contains("sortOrder") ? null : request.SortOrder ?? known?.SortOrder, cancellationToken);
        }

        return await DescribeAsync(calendars, items, scope, item, cancellationToken);
    }

    public async Task<TaskDetail> SetCompletedAsync(PrincipalScope scope, Guid id, string? occurrenceKey, bool isCompleted, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        var key = objects.Parse(item.Raw) is { IsRecurring: false, Main: not null } ? null : occurrenceKey;
        var patch = new Model.TaskPatch { Status = isCompleted ? Model.TaskProgress.Completed : Model.TaskProgress.NotStarted };
        var stored = await writer.UpdateAsync(new(scope.PrincipalId, item.AccountId), item.Id, null, DateTimeZone.Utc, (raw, context) => key is null
                ? editor.UpdateTask(raw, patch, Model.ExceptionHandling.Fail, context)
                : editor.UpdateTaskOccurrence(raw, key, patch, context),
            (_, _) => false, (services, current) => DescribeCurrentAsync(services, scope, current), cancellationToken);
        return await DescribeAsync(calendars, items, scope, stored!, cancellationToken);
    }

    public async Task ArrangeAsync(PrincipalScope scope, IReadOnlyList<TaskPlacement> places, CancellationToken cancellationToken)
    {
        var lists = await calendars.ListAsync(scope, cancellationToken);
        var tasks = (await items.ListTasksAsync(scope, [.. lists.Select(list => list.Id)], cancellationToken)).DistinctBy(task => task.Id).ToDictionary(task => task.Id.Value);
        var known = places.Where(place => tasks.ContainsKey(place.TaskId)).Select(place => (Task: tasks[place.TaskId], place.SortOrder)).ToList();
        if (known.Count == 0)
        {
            throw new ResourceNotFoundException("task");
        }

        foreach (var account in known.GroupBy(place => place.Task.AccountId))
        {
            var target = new AccountScope(scope.PrincipalId, account.Key);
            await store.ChangeAsync(target, StateTypes.Task, [.. account.Select(place => place.Task.CalendarId.Value).Distinct()], _ => items.SetTaskOrderAsync(
                target, [.. account.Select(place => new TaskPlacementDto(place.Task.CalendarId, place.Task.Uid ?? "", place.SortOrder))], clock.GetUtcNow(), cancellationToken), cancellationToken);
        }
    }

    public async Task MoveAsync(PrincipalScope scope, Guid id, Guid calendarId, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        var target = (await calendars.ListAsync(scope, cancellationToken)).FirstOrDefault(list => list.Id.Value == calendarId) ?? throw new ResourceNotFoundException("task list");
        if (target.AccountId != item.AccountId)
        {
            throw new GroupwareRefusedException(ProblemCodes.UnsupportedByAccount, "The list belongs to another account.");
        }

        var known = (await items.ListTasksAsync(scope, [item.CalendarId], cancellationToken)).FirstOrDefault(task => task.Id == item.Id);
        var account = new AccountScope(scope.PrincipalId, item.AccountId);
        var moved = await writer.MoveAsync(account, item.Id, target.Id, cancellationToken);
        if (known?.MyDay is not null && item.CalendarId != target.Id)
        {
            // My Day belongs to the task, the place by hand to the list it was in.
            await SetPreferenceAsync(account, moved, known.MyDay, null, cancellationToken);
        }
    }

    public async Task DeleteAsync(PrincipalScope scope, Guid id, string? ifMatch, CancellationToken cancellationToken)
    {
        var item = await FindAsync(scope, id, cancellationToken);
        await writer.UpdateAsync(new(scope.PrincipalId, item.AccountId), item.Id, ifMatch, DateTimeZone.Utc, (_, _) => null, (_, _) => false,
            (services, current) => DescribeCurrentAsync(services, scope, current), cancellationToken);
    }

    private static bool IsOpen(TaskDto task) => task.Summary.Task!.Progress is not (Model.TaskProgress.Completed or Model.TaskProgress.Cancelled);

    private static bool IsIn(TaskDto task, string view, DateOnly today) => view switch
    {
        "myDay" => task.MyDay == today,
        "important" => GroupwareMapping.ToImportance(task.Summary.Task!.Priority) == "high",
        "planned" => task.Summary.Task!.Due is not null,
        "assigned" => task.Summary.MyRole == Model.ParticipationRole.Attendee,
        _ => true
    };

    private static IOrderedEnumerable<TaskDto> Order(IEnumerable<TaskDto> tasks, TaskQuery query)
    {
        // What is done comes last in every order, the most recent first.
        var groups = tasks.OrderBy(task => !IsOpen(task)).ThenByDescending(task => IsOpen(task) ? null : task.Summary.Task!.CompletedAt);
        var ordered = query.SortBy switch
        {
            "due" => By(task => task.Summary.Task!.Due?.Local ?? "9999", query.Descending),
            "importance" => By(task => task.Summary.Task!.Priority switch { >= 1 and <= 4 => 0, >= 6 => 2, _ => 1 }, query.Descending),
            "title" => By(task => SearchText.Fold(task.Summary.Title), query.Descending),
            "created" => By(task => task.Summary.Task!.CreatedAt ?? DateTimeOffset.MinValue, query.Descending),
            "myDay" => By(task => task.MyDay ?? DateOnly.MinValue, query.Descending),
            _ => By(task => task.SortOrder ?? double.NegativeInfinity, query.Descending)
        };
        return ordered.ThenBy(task => task.SortOrder ?? double.NegativeInfinity).ThenByDescending(task => task.Summary.Task!.CreatedAt).ThenBy(task => task.Id.Value).ThenBy(task => task.Key, StringComparer.Ordinal);

        IOrderedEnumerable<TaskDto> By<TKey>(Func<TaskDto, TKey> key, bool isDescending) => isDescending ? groups.ThenByDescending(key) : groups.ThenBy(key);
    }

    private static Model.CalendarTask? MainOf(Model.ParsedCalendarObject content) => content.Tasks.FirstOrDefault(task => task.RecurrenceId is null);

    /// <summary>Minutes count from the due time, or from the start where there is none.</summary>
    private static IReadOnlyList<Model.ReminderDraft> ToReminders(IReadOnlyList<ReminderDraft> reminders, bool hasDue, bool hasStart, string pointer) =>
        !hasDue && !hasStart && reminders.Any(reminder => reminder.MinutesBefore is not null)
            ? throw GroupwareRefusedException.Invalid(pointer, "A task without a date can only have reminders at a fixed time.")
            : GroupwareInput.ToReminders(reminders, hasDue ? Model.ReminderAnchor.End : Model.ReminderAnchor.Start, pointer);

    private static Model.EventTime? ToTime(EventTime? time, CalendarDto calendar, string pointer)
    {
        if (time is null)
        {
            return null;
        }

        return time.Kind == "floating" && !calendar.Listed.Capabilities.HasFlag(Model.CalendarCapabilities.FloatingTimes)
            ? throw GroupwareRefusedException.Invalid(pointer, "This list needs a time zone.")
            : GroupwareInput.ToTime(time, pointer);
    }

    private static void CheckOrder(Model.EventTime? start, Model.EventTime? due, string pointer)
    {
        if (start is not null && due is not null && !IsOrdered(start, due))
        {
            throw GroupwareRefusedException.Invalid(pointer, "The due time is before the start, or of another kind.");
        }
    }

    private static bool IsOrdered(Model.EventTime start, Model.EventTime due) =>
        (start.Kind == Model.TimeKind.Date) == (due.Kind == Model.TimeKind.Date) && (start.Kind == Model.TimeKind.Floating) == (due.Kind == Model.TimeKind.Floating)
        && start.CoarseInstant <= due.CoarseInstant;

    private Task SetPreferenceAsync(AccountScope account, CalendarObjectDto item, DateOnly? myDay, double? sortOrder, CancellationToken cancellationToken) =>
        store.ChangeAsync(account, StateTypes.Task, [item.CalendarId.Value],
            _ => items.SetTaskPreferenceAsync(account, item.CalendarId, item.Uid ?? "", myDay, sortOrder, clock.GetUtcNow(), cancellationToken), cancellationToken);

    private async Task<TaskDetail> DescribeAsync(
        ICalendarRepository inCalendars, ICalendarItemRepository inItems, PrincipalScope scope, CalendarObjectDto stored, CancellationToken cancellationToken)
    {
        var calendar = (await inCalendars.ListAsync(scope, cancellationToken)).Single(list => list.Id == stored.CalendarId);
        var row = (await inItems.ListTasksAsync(scope, [stored.CalendarId], cancellationToken)).Where(task => task.Id == stored.Id).OrderBy(task => task.Key, StringComparer.Ordinal).FirstOrDefault()
            ?? throw new ResourceNotFoundException("task");
        var content = objects.Parse(stored.Raw);
        var key = row.Summary.Task!.OccurrenceKey;
        var shown = content.Tasks.FirstOrDefault(task => task.RecurrenceId is not null && ObjectIndexer.KeyOf(task) == key) ?? MainOf(content) ?? content.Tasks.First();
        var (notes, steps) = TaskNotes.Split(shown.Description);
        return new(row.ToSummary(calendar), notes, steps, [.. shown.Reminders.Select(reminder => ToSummary(reminder, shown))], MainOf(content)?.Recurrence.ToContract(), shown.PercentComplete);
    }

    /// <summary>For a task the due time is what minutes count from, so an end is nothing special.</summary>
    private static ReminderSummary ToSummary(Model.Reminder reminder, Model.CalendarTask task) => reminder.ToSummary() with
    {
        FromEnd = false,
        MinutesBefore = reminder is { Offset: { } offset, Anchor: Model.ReminderAnchor.Start } && task is { Start: { } start, Due: { } due }
            ? (int)-(offset - (due.CoarseInstant - start.CoarseInstant)).TotalMinutes
            : reminder.Offset is { } distance ? (int)-distance.TotalMinutes : null
    };

    private async Task<CurrentState> DescribeCurrentAsync(IServiceProvider services, PrincipalScope scope, CalendarObjectDto current) => new(Task:
        await DescribeAsync(services.GetRequiredService<ICalendarRepository>(), services.GetRequiredService<ICalendarItemRepository>(), scope, current, CancellationToken.None));

    private async Task<IReadOnlyList<CalendarDto>> ListCalendarsAsync(PrincipalScope scope, CancellationToken cancellationToken) =>
        [.. (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => calendar.Listed.Contents.HasFlag(Model.CalendarContents.Tasks))];

    private async Task<CalendarObjectDto> FindAsync(PrincipalScope scope, Guid id, CancellationToken cancellationToken) =>
        await items.FindAsync(scope, new(id), cancellationToken) is { IsTask: true } item ? item : throw new ResourceNotFoundException("task");
}
