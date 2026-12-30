using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Text;
using NodaTime;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>The edit commands of architecture/09, 8.7 as changes of text.</summary>
internal sealed class CalendarObjectEditor(ITimeZoneCatalog catalog, RecurrenceExpander expander) : ICalendarObjectEditor
{
    public string CreateEvent(EventDraft draft, EditContext context) => Create("VEVENT", draft.Uid, ItemPatch.From(draft), context);

    public string UpdateEvent(string raw, EventPatch patch, ExceptionHandling exceptions, EditContext context) =>
        Update(raw, ItemPatch.From(patch), exceptions, context);

    public string UpdateEventOccurrence(string raw, string occurrenceKey, EventPatch patch, EditContext context) =>
        UpdateOccurrence(raw, occurrenceKey, ItemPatch.From(patch), context);

    public SplitSeriesResult SplitEventSeries(
        string raw, string occurrenceKey, string newUid, EventPatch patch, ExceptionHandling exceptions, EditContext context)
    {
        var original = Open(raw, context);
        var following = original.CopyFrom(occurrenceKey, newUid);
        following.Update(ItemPatch.From(patch), exceptions);
        original.EndBefore(occurrenceKey);
        return new(original.Write(), following.Write());
    }

    public string CreateTask(TaskDraft draft, EditContext context) => Create("VTODO", draft.Uid, ItemPatch.From(draft), context);

    public string UpdateTask(string raw, TaskPatch patch, ExceptionHandling exceptions, EditContext context) =>
        Update(raw, ItemPatch.From(patch), exceptions, context);

    public string UpdateTaskOccurrence(string raw, string occurrenceKey, TaskPatch patch, EditContext context) =>
        UpdateOccurrence(raw, occurrenceKey, ItemPatch.From(patch), context);

    public string? DeleteOccurrence(string raw, string occurrenceKey, EditContext context)
    {
        var editor = Open(raw, context);
        return editor.DeleteOccurrence(occurrenceKey) ? editor.Write() : null;
    }

    public string? TruncateSeries(string raw, string occurrenceKey, EditContext context)
    {
        var editor = Open(raw, context);
        return editor.EndBefore(occurrenceKey) ? editor.Write() : null;
    }

    public string SetResponse(
        string raw, string? occurrenceKey, string attendeeAddress, ResponseStatus response, EditContext context)
    {
        var editor = Open(raw, context);
        editor.SetResponse(occurrenceKey, attendeeAddress, response);
        return editor.Write();
    }

    public string SendDelegate(string raw, string? occurrenceKey, string attendeeAddress, AttendeeDraft person, EditContext context)
    {
        var editor = Open(raw, context);
        editor.SendDelegate(occurrenceKey, attendeeAddress, person);
        return editor.Write();
    }

    public string CreateProposal(string raw, string? occurrenceKey, string attendeeAddress, (EventTime Start, EventTime End) times, EditContext context)
    {
        var editor = Open(raw, context);
        editor.Propose(occurrenceKey, attendeeAddress, ItemPatch.From(new EventPatch { Times = times }));
        return editor.Write();
    }

    public string MergeOccurrences(string raw, string message, EditContext context)
    {
        var editor = Open(raw, context);
        editor.TakeExceptions(Open(message, context));
        return editor.Write();
    }

    public string TakeFromMessage(string raw, bool keepsPeople)
    {
        var editor = Open(raw, new(Instant.MinValue, []));
        editor.TakeFromMessage(keepsPeople);
        return editor.Write();
    }

    public string CreateCopy(string raw, string? occurrenceKey, EditContext context, CopyDetail detail = CopyDetail.Everything, string busy = "", string? uid = null)
    {
        var editor = Open(raw, context);
        editor.PassOn(occurrenceKey, detail, busy, uid);
        return editor.Write();
    }

    public string? RepeatSeries(string before, string stored, EditContext context)
    {
        if (ContentDocument.Read(before, ParseLimits.Stored, out _) is not { } old || ContentDocument.Read(stored, ParseLimits.Stored, out _) is not { } now)
        {
            return null;
        }

        var (oldParts, parts) = (ReadParts(old), ReadParts(now));
        if (!parts.TryGetValue("", out var series) || !series.Item.FindAll("ATTENDEE").Any() || !IsOrganizer(series.Item, context)
            || oldParts.Keys.Union(parts.Keys).Count(key => oldParts.GetValueOrDefault(key).Text != parts.GetValueOrDefault(key).Text) < 2)
        {
            return null;
        }

        switch (series.Item.Find("PRIORITY")?.Value)
        {
            case null:
                series.Item.Set(ContentLine.Create("PRIORITY", "0"));
                return now.Write();
            case "0":
                series.Item.RemoveAll("PRIORITY");
                return now.Write();
            default:
                // Somebody has given it a priority, which is not ours to change.
                return null;
        }
    }

    public string ResolveFloatingTimes(string raw, DateTimeZone zone)
    {
        var editor = Open(raw, new(Instant.MinValue, []));
        editor.ResolveFloatingTimes(zone);
        return editor.Write();
    }

    /// <summary>The series under an empty key and its exceptions under the occurrence they stand for, each without the marks every write leaves.</summary>
    private static Dictionary<string, (ContentComponent Item, string Text)> ReadParts(ContentDocument document)
    {
        var parts = new Dictionary<string, (ContentComponent, string)>(StringComparer.Ordinal);
        foreach (var item in document.Root.Components.Where(component => component.Name == "VCALENDAR").SelectMany(calendar => calendar.Components).Where(CalendarObject.IsItem))
        {
            parts.TryAdd(item.Find("RECURRENCE-ID")?.Value ?? "",
                (item, string.Join('\n', item.Lines.Where(line => line.Name is not ("DTSTAMP" or "LAST-MODIFIED" or "SEQUENCE")).Select(line => line.Raw).Order(StringComparer.Ordinal))));
        }

        return parts;
    }

    private static bool IsOrganizer(ContentComponent item, EditContext context) => item.Find("ORGANIZER")?.Value is { } organizer
        && context.UserAddresses.Any(address => organizer.Equals($"mailto:{address}", StringComparison.OrdinalIgnoreCase));

    private SeriesEditor Open(string raw, EditContext context) => SeriesEditor.Open(raw, catalog, expander, context);

    private string Create(string itemName, string uid, ItemPatch patch, EditContext context)
    {
        var editor = SeriesEditor.Create(itemName, uid, catalog, expander, context);
        editor.Update(patch, ExceptionHandling.Fail);
        return editor.Write();
    }

    private string Update(string raw, ItemPatch patch, ExceptionHandling exceptions, EditContext context)
    {
        var editor = Open(raw, context);
        editor.Update(patch, exceptions);
        return editor.Write();
    }

    private string UpdateOccurrence(string raw, string occurrenceKey, ItemPatch patch, EditContext context)
    {
        var editor = Open(raw, context);
        editor.UpdateOccurrence(occurrenceKey, patch);
        return editor.Write();
    }
}
