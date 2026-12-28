using System.Buffers.Text;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using NodaTime;
using Model = Cowlook.Core.Calendar;

namespace Cowlook.Server.Services.Groupware;

internal sealed class ReminderService(
    ICalendarRepository calendars, ICalendarItemRepository items, IReminderStateRepository states, GroupwareStore store, TimeProvider clock) : IReminderService
{
    /// <summary>Somebody who comes back after a day off is not told about everything that is over.</summary>
    private static readonly Duration EventGrace = Duration.FromDays(1);
    private static readonly Duration TaskGrace = Duration.FromDays(30);

    /// <summary>Reminders that come earlier than this before an event are found only later.</summary>
    private static readonly TimeSpan LongestLead = TimeSpan.FromDays(35);
    private static readonly TimeSpan KeepStateFor = TimeSpan.FromDays(400);

    public async Task<ReminderListResponse> ListAsync(PrincipalScope scope, string zone, TimeSpan ahead, CancellationToken cancellationToken)
    {
        var display = GroupwareInput.ToZone(zone, "zone");
        var now = Instant.FromDateTimeOffset(clock.GetUtcNow());
        var until = now + Duration.FromTimeSpan(ahead);
        var known = (await calendars.ListAsync(scope, cancellationToken)).Where(calendar => calendar.Preference.RemindersEnabled).ToList();
        var byKey = (await states.ListAsync(scope, cancellationToken)).ToDictionary(state => (state.CalendarId, state.Uid, state.OccurrenceKey, state.AlarmKey));
        var found = new List<DueReminder>();

        var visible = known.Where(calendar => calendar.Preference.IsVisible).Select(calendar => calendar.Id).ToList();
        var from = (now - EventGrace - Duration.FromDays(1)).ToDateTimeOffset();
        foreach (var row in await items.ListWithReminderAsync(scope, visible, from, until.ToDateTimeOffset() + LongestLead, cancellationToken))
        {
            var isOver = row.End.ToInstant(display) < now - EventGrace;
            if (row.Summary.Status == Model.EventStatus.Cancelled || EventService.IsDeclined(row.Summary))
            {
                continue;
            }

            Add(row.ItemId, row.CalendarId, row.AccountId, row.Uid, row.Key, row.Summary, row.Start, row.End, isOver ? Instant.MaxValue : Instant.MinValue, isTask: false);
        }

        foreach (var task in await items.ListTasksAsync(scope, [.. known.Select(calendar => calendar.Id)], cancellationToken))
        {
            var state = task.Summary.Task!;
            if (task.Key.Length == 0 && state.Progress is not (Model.TaskProgress.Completed or Model.TaskProgress.Cancelled) && task.Summary.Reminders.Count != 0)
            {
                Add(task.Id, task.CalendarId, task.AccountId, task.Uid, state.OccurrenceKey ?? "", task.Summary, state.Start ?? state.Due, state.Due ?? state.Start, now - TaskGrace, isTask: true);
            }
        }

        return new([.. found.OrderBy(item => item.DueAt).ThenBy(item => item.Id, StringComparer.Ordinal)], until.ToDateTimeOffset());

        void Add(CalendarItemId id, CalendarId calendarId, AccountId accountId, string? uid, string key, ItemSummaryDto summary, CalendarTimeDto? start, CalendarTimeDto? end, Instant oldest, bool isTask)
        {
            // Several reminders of one event are steps towards the same thing: of those that are over only the last one counts.
            var times = summary.Reminders.Where(reminder => reminder.Action == Model.ReminderAction.Display)
                .Select(reminder => (Reminder: reminder, At: FindTime(reminder, start, end, display))).Where(item => item.At is not null).OrderBy(item => item.At).ToList();
            var last = times.FindLastIndex(item => item.At <= now);
            foreach (var (reminder, at) in times.Skip(Math.Max(last, 0)))
            {
                var alarm = UidKey.From(reminder.Key);
                var state = uid is null ? null : byKey.GetValueOrDefault((calendarId, uid, key, alarm));
                var dueAt = state?.SnoozedUntil is { } snoozed ? Instant.FromDateTimeOffset(snoozed) : at!.Value;
                if (state is { SnoozedUntil: null } || dueAt > until || (state is null && at < oldest))
                {
                    continue;
                }

                var shown = isTask ? end : start;
                found.Add(new(ToId(id, key, alarm), isTask ? "task" : "event", id.Value, key.Length == 0 ? null : key, calendarId.Value, accountId.Value, summary.Title,
                    summary.Location, shown?.ToContract(), shown?.ToDisplay(display), shown?.Kind == Model.TimeKind.Date, summary.JoinUrl, dueAt.ToDateTimeOffset(),
                    dueAt <= now ? "due" : state is null ? "pending" : "snoozed"));
            }
        }
    }

    public Task SnoozeAsync(PrincipalScope scope, IReadOnlyList<string> ids, TimeSpan duration, CancellationToken cancellationToken) =>
        SetAsync(scope, ids, clock.GetUtcNow() + duration, cancellationToken);

    public Task DismissAsync(PrincipalScope scope, IReadOnlyList<string> ids, CancellationToken cancellationToken) => SetAsync(scope, ids, null, cancellationToken);

    private static Instant? FindTime(ItemReminderDto reminder, CalendarTimeDto? start, CalendarTimeDto? end, DateTimeZone zone)
    {
        if (reminder.At is { } fixedTime)
        {
            return Instant.FromDateTimeOffset(fixedTime);
        }

        var anchor = reminder.Anchor == Model.ReminderAnchor.End ? end : start;
        return anchor is null ? null : anchor.ToInstant(zone) + Duration.FromSeconds(reminder.OffsetSeconds ?? 0);
    }

    private static string ToId(CalendarItemId id, string key, string alarm) => $"{id.Value:N}.{key}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(alarm))}";

    private static (CalendarItemId Item, string Key, string Alarm)? ReadId(string text)
    {
        var parts = text.Split('.');
        try
        {
            return parts is [var id, var key, var alarm] && Guid.TryParseExact(id, "N", out var item) && key.Length <= 20
                ? (new(item), key, Encoding.UTF8.GetString(Base64Url.DecodeFromChars(alarm)))
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task SetAsync(PrincipalScope scope, IReadOnlyList<string> ids, DateTimeOffset? snoozedUntil, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var wanted = new List<ReminderStateDto>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal).Select(ReadId).OfType<(CalendarItemId Item, string Key, string Alarm)>())
        {
            if (await items.FindAsync(scope, id.Item, cancellationToken) is { Uid: { } uid } item)
            {
                wanted.Add(new(item.AccountId, item.CalendarId, uid, id.Key, UidKey.From(id.Alarm), snoozedUntil, now + KeepStateFor));
            }
        }

        foreach (var group in wanted.GroupBy(state => state.AccountId))
        {
            var account = new AccountScope(scope.PrincipalId, group.Key);
            await store.ChangeAsync(account, StateTypes.Reminder, null, async _ =>
            {
                foreach (var state in group)
                {
                    await states.PutAsync(account, state, now, cancellationToken);
                }
            }, cancellationToken);
        }
    }
}
