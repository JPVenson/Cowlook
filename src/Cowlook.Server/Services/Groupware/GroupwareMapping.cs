using System.Globalization;
using Cowlook.Contracts;
using Cowlook.Core.Calendar;
using Cowlook.Core.Repositories;
using NodaTime;
using NodaTime.Text;
using EventTime = Cowlook.Contracts.EventTime;
using RecurrencePattern = Cowlook.Contracts.RecurrencePattern;

namespace Cowlook.Server.Services.Groupware;

/// <summary>From the store and the calendar model to the contracts.</summary>
internal static class GroupwareMapping
{
    private static readonly LocalDateTimePattern Local = LocalDateTimePattern.CreateWithInvariantCulture(CalendarTimeDto.LocalFormat);

    public static string ToEtag(long change) => string.Create(CultureInfo.InvariantCulture, $"\"{change}\"");

    /// <summary>The name of a value in the API: the same with a small first letter.</summary>
    public static string ToName<T>(this T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static EventTime ToContract(this CalendarTimeDto time) => time.Kind switch
    {
        TimeKind.Date => new("date", Date: DateOnly.ParseExact(time.Local[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture)),
        TimeKind.Floating => new("floating", time.Local),
        TimeKind.Utc => new("utc", Utc: time.Coarse),
        _ => new("zoned", time.Local, time.Zone, time.Coarse, SourceZone: time.SourceZone)
    };

    /// <summary>The wall-clock time for somebody in the given zone.</summary>
    public static string ToDisplay(this CalendarTimeDto time, DateTimeZone zone) =>
        time.IsLocal ? time.Local : Local.Format(Instant.FromDateTimeOffset(time.Coarse).InZone(zone).LocalDateTime);

    /// <summary>The instant at which a time begins for somebody in the given zone.</summary>
    public static Instant ToInstant(this CalendarTimeDto time, DateTimeZone zone) => !time.IsLocal
        ? Instant.FromDateTimeOffset(time.Coarse)
        : Local.Parse(time.Local).Value.InZoneLeniently(zone).ToInstant();

    public static CalendarSummary ToSummary(this CalendarDto calendar, GroupwareAccountDto? account)
    {
        var listed = calendar.Listed;
        var canWrite = listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents);
        return new(calendar.Id.Value, calendar.AccountId.Value, calendar.Name, listed.Description, calendar.Preference.Color,
            listed.Kind.ToKindName(),
            listed.Access.ToAccessName(),
            listed.Kind == CalendarKind.Own ? null : listed.OwnerAddress,
            listed.Contents.HasFlag(CalendarContents.Events), listed.Contents.HasFlag(CalendarContents.Tasks), calendar.Preference.IsVisible, calendar.Preference.SortOrder,
            calendar.Preference.RemindersEnabled, calendar.Preference.IsDefault, calendar.Preference.IsDefaultTaskList, canWrite,
            listed.Capabilities.HasFlag(CalendarCapabilities.ManageCalendar), listed.Capabilities.HasFlag(CalendarCapabilities.Attendees),
            listed.Kind == CalendarKind.External ? new(SchedulingMode.None.ToName(), SchedulingMode.None.ToName())
                : new((account?.OrganizerMail ?? SchedulingMode.None).ToName(), (account?.Replies ?? SchedulingMode.None).ToName()),
            calendar.ComparedAt is not null, CalendarSourceKey.FindSource(listed.RemoteKey),
            CanShare: listed.Capabilities.HasFlag(CalendarCapabilities.Sharing), CanLeave: listed.Capabilities.HasFlag(CalendarCapabilities.Unsubscribe),
            CanRemindByMail: listed.Capabilities.HasFlag(CalendarCapabilities.EmailReminders), CanLink: canWrite && listed.Capabilities.HasFlag(CalendarCapabilities.Attachments),
            MakesBusy: listed.Capabilities.HasFlag(CalendarCapabilities.BusyChoice) ? !listed.Capabilities.HasFlag(CalendarCapabilities.LeftOutOfBusy) : null);
    }

    public static string ToAccessName(this CalendarAccess access) =>
        access switch { CalendarAccess.Owner => "owner", CalendarAccess.ReadWrite => "write", CalendarAccess.ReadOnly => "read", _ => "freeBusy" };

    private static string ToKindName(this CalendarKind kind) => kind == CalendarKind.SharedWithMe ? "shared" : kind.ToName();

    public static CalendarSourceSummary ToSummary(this CalendarSourceDto source) => new(source.Id, source.Account.AccountId.Value, source.Kind.ToName(), source.Name, source.Host,
        source.UserName, source.State.ReadAt, source.State.Problem);

    /// <summary>Whether an answer from this calendar reaches the organiser. Another server may send it or not, and nobody here would know.</summary>
    public static bool CanAnswer(this ListedCalendarDto calendar) => calendar.Capabilities.HasFlag(CalendarCapabilities.WriteEvents) && calendar.Kind != CalendarKind.External;

    public static EventSummary ToSummary(this OccurrenceDto occurrence, CalendarDto calendar, DateTimeZone zone)
    {
        var summary = occurrence.Summary;
        var canWrite = calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents);
        return new(occurrence.ItemId.Value, occurrence.Key.Length == 0 ? null : occurrence.Key, occurrence.CalendarId.Value, occurrence.AccountId.Value,
            occurrence.ItemKey.Length != 0 ? "exception" : occurrence.Key.Length != 0 ? "occurrence" : occurrence.IsRecurring ? "series" : "single",
            summary.Title, summary.Location, occurrence.Start.ToContract(), occurrence.End.ToContract(), occurrence.Start.ToDisplay(zone), occurrence.End.ToDisplay(zone),
            occurrence.Start.Kind == TimeKind.Date, summary.ShowAs.ToName(), summary.Classification.ToName(), summary.Status.ToName(), occurrence.IsRecurring,
            summary.MyRole == ParticipationRole.Organizer && summary.HasAttendees,
            summary.OrganizerAddress is { } address ? new(summary.OrganizerName, address) : null,
            summary.MyRole == ParticipationRole.Attendee ? summary.MyResponse.ToName() : null, summary.HasAttendees,
            summary.Reminders.Any(reminder => reminder.Action == ReminderAction.Display), summary.HasAttachments, summary.Categories, summary.JoinUrl,
            canWrite && IsMine(summary), calendar.Listed.CanAnswer() && summary.MyRole == ParticipationRole.Attendee, ToEtag(occurrence.Change));
    }

    /// <summary>A meeting belongs to its organiser. Everything without an organiser belongs to whoever may write in the calendar.</summary>
    public static bool IsMine(ItemSummaryDto summary) =>
        summary.OrganizerAddress is null || summary.MyRole == ParticipationRole.Organizer || !summary.HasAttendees;

    public static AttendeeSummary ToSummary(this Attendee attendee, IReadOnlyList<string> userAddresses) => new(attendee.Address, attendee.Name, attendee.Role.ToName(),
        attendee.Kind.ToName(), attendee.Response.ToName(), userAddresses.Contains(attendee.Address, StringComparer.OrdinalIgnoreCase));

    public static ReminderSummary ToSummary(this Reminder reminder) => new(reminder.Key, reminder.Action.ToName(),
        reminder.Offset is { } offset ? (int)-offset.TotalMinutes : null, reminder.Offset is not null && reminder.Anchor == ReminderAnchor.End, reminder.At?.ToDateTimeOffset());

    public static Recurrence? ToContract(this RecurrenceSpec? recurrence)
    {
        if (recurrence is null)
        {
            return null;
        }

        return recurrence is { Pattern: { } pattern, Range: { } range }
            ? new(new RecurrencePattern(pattern.Type.ToName(), pattern.Interval,
                    pattern.DaysOfWeek.Count == 0 ? null : [.. pattern.DaysOfWeek.Select(day => day.ToName())],
                    pattern.Type == RecurrencePatternType.Weekly ? pattern.FirstDayOfWeek.ToName() : null, pattern.DayOfMonth, pattern.Month, pattern.Position?.ToName()),
                range.Until is { } until ? new DateOnly(until.Year, until.Month, until.Day) : null, range.Count)
            : new(Rule: recurrence.RuleTexts.Count == 0 ? "RDATE" : recurrence.RuleTexts[0]);
    }

    public static string ToImportance(int priority) => priority switch { >= 1 and <= 4 => "high", >= 6 => "low", _ => "normal" };

    public static TaskSummary ToSummary(this TaskDto task, CalendarDto calendar)
    {
        var (summary, state) = (task.Summary, task.Summary.Task!);
        return new(task.Id.Value, state.OccurrenceKey, task.CalendarId.Value, task.AccountId.Value, summary.Title, state.Progress.ToName(),
            state.Progress == TaskProgress.Completed, state.CompletedAt, ToImportance(state.Priority), state.Start?.ToContract(), state.Due?.ToContract(), task.IsRecurring,
            summary.Reminders.Any(reminder => reminder.Action == ReminderAction.Display), state.HasNotes, state.StepCount, state.CompletedStepCount, task.MyDay, task.SortOrder,
            summary.Categories, summary is { MyRole: ParticipationRole.Attendee, OrganizerAddress: { } address } ? new(summary.OrganizerName, address) : null, state.CreatedAt,
            calendar.Listed.Capabilities.HasFlag(CalendarCapabilities.WriteEvents), ToEtag(task.Change));
    }
}
