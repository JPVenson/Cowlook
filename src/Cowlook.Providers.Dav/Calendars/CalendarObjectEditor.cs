using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Recurrence;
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

    public string ResolveFloatingTimes(string raw, DateTimeZone zone)
    {
        var editor = Open(raw, new(Instant.MinValue, []));
        editor.ResolveFloatingTimes(zone);
        return editor.Write();
    }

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
