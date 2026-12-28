using NodaTime;

namespace Cowlook.Core.Calendar;

/// <summary>
/// Combines a series with its extra dates, excluded dates and exceptions (architecture/09, 8.2). A pure function.
/// </summary>
public sealed class OccurrenceBuilder(IRecurrenceExpander expander)
{
    // Dates and floating times are stored as if they were UTC. A window has to be this much wider to hold all of them
    // for every zone on earth (architecture/09, 8.4).
    private static readonly Duration WidenStart = Duration.FromHours(12);
    private static readonly Duration WidenEnd = Duration.FromHours(14);

    /// <summary>
    /// Builds everything that can touch the window in any display zone. <see cref="Occurrence.Overlaps"/> filters exactly.
    /// </summary>
    public OccurrenceSet Build(ParsedCalendarObject content, Interval window, ExpansionLimits limits)
    {
        var main = content.Main;
        var exceptions = content.Items.Where(item => item.RecurrenceId is not null).ToList();
        var result = new List<Occurrence>();
        var status = ExpansionStatus.Complete;
        if (main is { Recurrence: null, AnchorStart: not null })
        {
            Add(result, main, null, main.AnchorStart, main.AnchorEnd!, window);
        }
        else if (main is { Recurrence: { } recurrence, AnchorStart: { } seriesStart })
        {
            var replaced = exceptions.Select(item => item.OccurrenceKey).ToHashSet(StringComparer.Ordinal);
            status = AddSeries(result, main, recurrence, seriesStart, replaced, window, limits);
        }

        foreach (var exception in exceptions.Where(item => item.AnchorStart is not null))
        {
            Add(result, exception, exception.OccurrenceKey, exception.AnchorStart!, exception.AnchorEnd!, window);
        }

        return new([.. result.OrderBy(item => item.Start.CoarseInstant).ThenBy(item => item.End.CoarseInstant)], status);
    }

    /// <summary>Finds the bounds of a resource, so that a query can leave it out without expanding it.</summary>
    public SeriesExtent FindExtent(ParsedCalendarObject content, ExpansionLimits limits)
    {
        var timed = content.Items.Where(item => item.AnchorStart is not null).ToList();
        if (timed.Count == 0)
        {
            return new(null, null);
        }

        var first = timed.MinBy(item => item.AnchorStart!.CoarseInstant)!.AnchorStart;
        Instant? end = timed.Max(item => item.AnchorEnd!.CoarseInstant);
        if (content.Main is { Recurrence: { } recurrence, AnchorStart: { } start } main)
        {
            var last = expander.FindLast(new(start, recurrence.RuleTexts, recurrence.ExtraDates), limits);
            end = last is null ? null : Max(end.Value, EndOf(main, last).CoarseInstant);
        }

        return new(first, end);
    }

    /// <summary>The original start of an occurrence, or null if the series has none with this key.</summary>
    public EventTime? FindOccurrence(CalendarItem series, string occurrenceKey, ExpansionLimits limits)
    {
        if (series is not { Recurrence: { } recurrence, AnchorStart: { } start }
            || OccurrenceKey.Parse(occurrenceKey, start) is not { } original
            || IsExcluded(recurrence, start, original))
        {
            return null;
        }

        var instant = original.CoarseInstant;
        var found = expander.Expand(new(start, recurrence.RuleTexts, recurrence.ExtraDates),
            new(instant, instant + Duration.FromSeconds(1)), limits);
        return found.Starts.FirstOrDefault(item => item.CoarseInstant == instant);
    }

    /// <summary>The end of an occurrence that starts at the given time.</summary>
    public static EventTime EndOf(CalendarItem item, EventTime start)
    {
        if (item.NominalDuration is { } duration)
        {
            return start.Plus(duration);
        }

        var length = item.AnchorEnd!.CoarseInstant - item.AnchorStart!.CoarseInstant;
        if (item.AnchorEnd.Kind == TimeKind.Zoned && start.Kind == TimeKind.Zoned && !item.AnchorEnd.Zone!.Equals(start.Zone))
        {
            // A flight that starts in one zone and ends in another keeps both.
            return item.AnchorEnd.WithInstant(start.CoarseInstant + length);
        }

        return start.WithInstant(start.CoarseInstant + length);
    }

    private static bool IsExcluded(RecurrenceSpec recurrence, EventTime seriesStart, EventTime start) =>
        recurrence.ExcludedDates.Any(excluded => OccurrenceKey.Align(excluded, seriesStart).CoarseInstant == start.CoarseInstant);

    private static Instant Max(Instant left, Instant right) => left > right ? left : right;

    private static void Add(
        List<Occurrence> result, CalendarItem item, string? key, EventTime start, EventTime end, Interval window)
    {
        var isCoarse = start.Kind is TimeKind.Date or TimeKind.Floating;
        var from = isCoarse ? window.Start - WidenStart : window.Start;
        var to = isCoarse ? window.End + WidenEnd : window.End;
        if (start.CoarseInstant < to && (end.CoarseInstant > from || start.CoarseInstant >= from))
        {
            result.Add(new(item, key, start, end));
        }
    }

    private ExpansionStatus AddSeries(
        List<Occurrence> result, CalendarItem main, RecurrenceSpec recurrence, EventTime seriesStart,
        HashSet<string?> replaced, Interval window, ExpansionLimits limits)
    {
        // An occurrence that began before the window can reach into it. A day is added for lengths that cross a clock change.
        var length = EndOf(main, seriesStart).CoarseInstant - seriesStart.CoarseInstant;
        var from = window.Start - Max(length, Duration.Zero) - Duration.FromDays(1);
        var expansion = expander.Expand(new(seriesStart, recurrence.RuleTexts, recurrence.ExtraDates),
            new(from, window.End + WidenEnd), limits);
        var excluded = recurrence.ExcludedDates
            .Select(item => OccurrenceKey.Align(item, seriesStart).CoarseInstant).ToHashSet();
        foreach (var start in expansion.Starts)
        {
            var key = OccurrenceKey.Format(start);
            if (!excluded.Contains(start.CoarseInstant) && !replaced.Contains(key))
            {
                Add(result, main, key, start, EndOf(main, start), window);
            }
        }

        return expansion.Status;
    }

    private static Duration Max(Duration left, Duration right) => left > right ? left : right;
}
