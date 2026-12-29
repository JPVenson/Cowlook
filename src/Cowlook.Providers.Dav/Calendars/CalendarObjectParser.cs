using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Text;

namespace Cowlook.Providers.Dav.Calendars;

/// <summary>Reads iCalendar text through the line model.</summary>
internal sealed class CalendarObjectParser(ITimeZoneCatalog catalog) : ICalendarObjectParser
{
    public ParsedCalendarObject Parse(string raw, ParseLimits limits)
    {
        try
        {
            var document = ContentDocument.Read(raw, limits, out var status);
            return document is null ? new(status, CalendarObjectMarks.None, null, null, []) : Parse(document);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Strangers send these objects. Whatever goes wrong with one concerns this one only.
            return new(ParseStatus.Failed, CalendarObjectMarks.None, null, null, []);
        }
    }

    public AttachedFile? ReadAttachment(string raw, string id)
    {
        try
        {
            var line = ContentDocument.Read(raw, ParseLimits.Stored, out _)?.Root.Components.Where(component => component.Name == "VCALENDAR").SelectMany(calendar => calendar.Components)
                .SelectMany(component => component.FindAll("ATTACH")).FirstOrDefault(line => ItemReader.ReadAttachment(line).InlineId == id);
            return line is null ? null : new(ItemReader.ReadAttachment(line).FileName, Convert.FromBase64String(line.Value));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Strangers send these objects.
            return null;
        }
    }

    public ParsedCalendarObject Parse(ContentDocument document)
    {
        var calendars = document.Root.Components.Where(component => component.Name == "VCALENDAR").ToList();
        if (calendars.Count == 0)
        {
            return new(ParseStatus.Failed, CalendarObjectMarks.None, null, null, []);
        }

        var items = new List<CalendarItem>();
        var marks = CalendarObjectMarks.None;
        var isPartial = document.IsDamaged;
        foreach (var calendar in calendars)
        {
            var zones = new ZoneTable(calendar, catalog);
            foreach (var component in calendar.Components.Where(CalendarObject.IsItem))
            {
                if (ItemReader.Read(component, zones) is { } item)
                {
                    items.Add(item);
                    marks |= FindMarks(component);
                }
                else
                {
                    isPartial = true;
                }
            }

            marks |= zones.HasFallback ? CalendarObjectMarks.ZoneFallback : 0;
        }

        var ordered = items.OrderBy(item => item.RecurrenceId is null ? 0 : 1).ToList();
        AlignExceptions(ordered);
        var main = ordered.FirstOrDefault(item => item.RecurrenceId is null);
        marks |= main is null && ordered.Count != 0 ? CalendarObjectMarks.OrphanExceptions : 0;
        marks |= ordered.Select(item => item.Uid).Distinct(StringComparer.Ordinal).Skip(1).Any() ? CalendarObjectMarks.HasSeveralUids : 0;
        return new(isPartial ? ParseStatus.Partial : ParseStatus.Ok, marks, ordered.FirstOrDefault()?.Uid,
            calendars[0].Find("METHOD")?.Value.Trim().ToUpperInvariant(), ordered);
    }

    /// <summary>Gives every exception the key of the occurrence it replaces, in the value type of its series.</summary>
    private static void AlignExceptions(List<CalendarItem> items)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index] is { RecurrenceId: { } original } exception)
            {
                var seriesStart = items.Find(item => item.RecurrenceId is null && item.Uid == exception.Uid)?.AnchorStart;
                items[index] = exception with
                {
                    OccurrenceKey = OccurrenceKey.Format(seriesStart is null ? original : OccurrenceKey.Align(original, seriesStart))
                };
            }
        }
    }

    private static CalendarObjectMarks FindMarks(ContentComponent component)
    {
        var marks = CalendarObjectMarks.None;
        if (component.FindAll("RRULE").Skip(1).Any() || component.Find("EXRULE") is not null)
        {
            marks |= CalendarObjectMarks.HasSeveralRules;
        }

        if (component.Find("RECURRENCE-ID")?.Parameter("RANGE") is not null)
        {
            marks |= CalendarObjectMarks.HasThisAndFuture;
        }

        return marks;
    }
}
