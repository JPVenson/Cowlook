using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Calendar;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Mail;
using Cowlook.Core.Providers;
using Cowlook.Core.Repositories;
using NodaTime;

namespace Cowlook.Server.Services.Groupware;

/// <summary>Reads from the text of a calendar object what lists and views need. A pure function but for the time of day.</summary>
internal sealed class ObjectIndexer(ICalendarObjectParser parser, OccurrenceBuilder builder, ITimeZoneCatalog zones, TimeProvider clock)
{
    /// <summary>Raise it with every change of what is stored. All objects are then read again.</summary>
    private const int Version = 2;

    /// <summary>Occurrences of series are stored for this period around today (architecture/09, 8.4). Further ones are worked out when needed.</summary>
    private static readonly Duration Before = Duration.FromDays(366);
    private static readonly Duration After = Duration.FromDays(731);

    /// <summary>The period is moved when so much of it is missing.</summary>
    private static readonly Duration Slack = Duration.FromDays(31);

    private static readonly Interval Always = new(Instant.FromUtc(1, 1, 3, 0, 0), Instant.FromUtc(9990, 1, 1, 0, 0));

    /// <summary>A task that repeats every day is looked through for about thirty years.</summary>
    private static readonly ExpansionLimits TaskLimits = new(10_000, 1_000, TimeSpan.FromMilliseconds(250));

    /// <summary>The period in which the stored occurrences of every series are complete.</summary>
    public Interval StoredPeriod => new(Now - Before + Slack, Now + After - Slack - Slack);

    /// <summary>Series that end before this are expanded again.</summary>
    public DateTimeOffset NeededUntil => (Now + After - Slack).ToDateTimeOffset();

    private Instant Now => Instant.FromDateTimeOffset(clock.GetUtcNow());

    /// <summary>What the rows depend on besides the text.</summary>
    public string VersionFor(GroupwareAccountDto account) => $"{Version}/{zones.DataVersion}/"
        + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', account.UserAddresses))))[..12];

    public ParsedCalendarObject Parse(string raw) => parser.Parse(raw, ParseLimits.Stored);

    /// <param name="id">The id the object has to get, or null.</param>
    public IndexedObjectDto Index(RemoteObject item, CalendarItemId? id, GroupwareAccountDto account)
    {
        var version = VersionFor(account);

        // The database cannot store this character, and no calendar needs it.
        var raw = item.Raw.Replace("\0", "", StringComparison.Ordinal);
        var content = Parse(raw);
        var uid = content.Uid is { } text ? UidKey.From(text) : null;
        var isTask = content.Items.Count != 0 && content.Items[0] is CalendarTask;
        if (content.Items.Count == 0 || content.Status is ParseStatus.Failed or ParseStatus.TooLarge)
        {
            return Unreadable(content.Status == ParseStatus.Ok ? ParseStatus.Failed : content.Status);
        }

        try
        {
            return Index(item, id, account, raw, content, uid, isTask, version);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // One object nobody can make sense of must not keep the others out of the calendar.
            return Unreadable(ParseStatus.Failed);
        }

        IndexedObjectDto Unreadable(ParseStatus status) => new(id, item.Key, item.Version, raw, uid, isTask, status, IsRecurring: false, null, null, null, version, [], []);
    }

    private IndexedObjectDto Index(
        RemoteObject item, CalendarItemId? id, GroupwareAccountDto account, string raw, ParsedCalendarObject content, string? uid, bool isTask, string version)
    {
        var extent = builder.FindExtent(content, ExpansionLimits.Default);
        var end = extent.End?.ToDateTimeOffset();
        var first = extent.FirstStart?.CoarseInstant.ToDateTimeOffset();
        if (isTask)
        {
            return new(id, item.Key, item.Version, raw, uid, IsTask: true, content.Status, content.IsRecurring, first, end, null, version,
                IndexTask(content, account.UserAddresses), []);
        }

        var until = Now + After;
        var occurrences = builder.Build(content, content.IsRecurring ? new(Now - Before, until) : Always, ExpansionLimits.Default).Items;
        return new(id, item.Key, item.Version, raw, uid, IsTask: false, content.Status, content.IsRecurring, first, end,
            content.IsRecurring ? until.ToDateTimeOffset() : null, version,
            [.. content.Items.Select(part => new IndexedItemDto(KeyOf(part), Summarize(part, account.UserAddresses), Describe(part))).DistinctBy(part => part.Key)],
            [.. occurrences.Select(occurrence => new IndexedOccurrenceDto(occurrence.Key ?? "", KeyOf(occurrence.Item), CalendarTimeDto.From(occurrence.Start),
                CalendarTimeDto.From(occurrence.End), occurrence.Item.Reminders.Any(reminder => reminder.Action == ReminderAction.Display)))
                .DistinctBy(occurrence => occurrence.Key)]);
    }

    public static string KeyOf(CalendarItem item) => item.RecurrenceId is null ? "" : item.OccurrenceKey ?? OccurrenceKey.Format(item.RecurrenceId);

    public static ItemSummaryDto Summarize(CalendarItem item, IReadOnlyList<string> userAddresses)
    {
        var me = MyParticipation.Of(item, userAddresses);
        var calendarEvent = item as CalendarEvent;
        return new()
        {
            Title = item.Title,
            Location = calendarEvent?.Location,
            Status = calendarEvent?.Status ?? EventStatus.Confirmed,
            ShowAs = calendarEvent?.ShowAs ?? ShowAs.Free,
            Classification = item.Classification,
            Categories = item.Categories,
            JoinUrl = calendarEvent?.JoinUrl,
            OrganizerName = item.Organizer?.Name,
            OrganizerAddress = item.Organizer?.Address,
            MyRole = me.Role,
            MyResponse = me.Response,
            HasAttendees = item.Attendees.Count != 0,
            HasAttachments = calendarEvent?.Attachments.Count > 0,
            Reminders = [.. item.Reminders.Select(reminder => new ItemReminderDto(reminder.Key, reminder.Action, reminder.Anchor,
                reminder.Offset is { } offset ? (long)offset.TotalSeconds : null, reminder.At?.ToDateTimeOffset()))]
        };
    }

    /// <summary>What somebody may remember of an event: what it is about, where, and who is there.</summary>
    private static string Describe(CalendarItem item) => SearchText.Fold(string.Join('\n', new[]
    {
        item.Title, (item as CalendarEvent)?.Location, item.Description, item.Organizer?.Name, item.Organizer?.Address
    }.Concat(item.Categories).Concat(item.Attendees.SelectMany(attendee => new[] { attendee.Name, attendee.Address })).Where(text => !string.IsNullOrWhiteSpace(text))));

    /// <summary>The occurrences of an event that are not stored, because they are too far away.</summary>
    public IEnumerable<OccurrenceDto> Expand(CalendarObjectDto item, IReadOnlyList<string> userAddresses, Interval window, DateTimeZone zone)
    {
        var content = Parse(item.Raw);
        return builder.Build(content, window, ExpansionLimits.Default).Items.Where(occurrence => occurrence.Overlaps(window, zone))
            .Select(occurrence => new OccurrenceDto(item.Id, item.AccountId, item.CalendarId, item.Uid, occurrence.Key ?? "", KeyOf(occurrence.Item),
                CalendarTimeDto.From(occurrence.Start), CalendarTimeDto.From(occurrence.End), content.IsRecurring, Summarize(occurrence.Item, userAddresses), item.Change));
    }

    /// <summary>
    /// The task itself with its next open occurrence, and each occurrence that was completed. Nobody wants to see a task that repeats
    /// a hundred times in a list.
    /// </summary>
    private List<IndexedItemDto> IndexTask(ParsedCalendarObject content, IReadOnlyList<string> userAddresses)
    {
        var result = new List<IndexedItemDto>();
        var occurrences = content.IsRecurring ? builder.Build(content, Always, TaskLimits).Items : [];
        var completed = content.Tasks.Where(task => task.RecurrenceId is not null && task.IsCompleted).ToList();
        if (content.Main is CalendarTask main)
        {
            var next = occurrences.FirstOrDefault(occurrence => occurrence.Item is CalendarTask { Status: not (TaskProgress.Completed or TaskProgress.Cancelled) });
            if (next is { Item: CalendarTask shown })
            {
                result.Add(new("", SummarizeTask(shown, next.Key, shown.Start is null ? null : next.Start, shown.Due is null ? null : next.End, userAddresses)));
            }
            else
            {
                // A series whose last occurrence is done is done as a whole.
                var isDone = content.IsRecurring && !main.IsCompleted && completed.Count != 0;
                result.Add(new("", SummarizeTask(isDone ? main with { Status = TaskProgress.Completed, CompletedAt = completed.Max(task => task.CompletedAt) } : main,
                    null, main.Start, main.Due, userAddresses)));
            }
        }

        result.AddRange(completed.Select(task => new IndexedItemDto(KeyOf(task), SummarizeTask(task, KeyOf(task), task.Start, task.Due, userAddresses))));
        return [.. result.DistinctBy(item => item.Key)];
    }

    private static ItemSummaryDto SummarizeTask(CalendarTask task, string? key, EventTime? start, EventTime? due, IReadOnlyList<string> userAddresses)
    {
        var (notes, steps) = TaskNotes.Split(task.Description);
        return Summarize(task, userAddresses) with
        {
            Task = new(key, start is null ? null : CalendarTimeDto.From(start), due is null ? null : CalendarTimeDto.From(due), task.Status,
                task.CompletedAt?.ToDateTimeOffset(), task.Priority, notes is not null, steps.Count, steps.Count(step => step.IsCompleted),
                task.CreatedAt?.ToDateTimeOffset(), SearchText.Fold($"{task.Title}\n{task.Description}"))
        };
    }
}
