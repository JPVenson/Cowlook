using Cowlook.Core.Calendar;
using NodaTime;

namespace Cowlook.Providers.Dav.Recurrence;

/// <summary>
/// Expands a series in the wall-clock time of its own zone and converts afterwards (architecture/09, 8.5). It is cowlook's
/// own evaluator: Ical.Net 5.2.4 is an hour off on the day of a clock change if the rule names hours, and doubles dates of
/// some yearly rules.
/// </summary>
internal sealed class RecurrenceExpander(TimeProvider clock) : IRecurrenceExpander
{
    // Near a clock change the order of local times is not the order of instants. This much is looked at beyond the end.
    private static readonly Duration Slack = Duration.FromDays(2);

    private static readonly LocalDateTime EndOfTime = new(9980, 1, 1, 0, 0);

    public ExpansionResult Expand(RecurrenceInput series, Interval window, ExpansionLimits limits)
    {
        var budget = new ExpansionBudget(limits, clock);
        var starts = new SortedDictionary<Instant, EventTime>();
        void Add(EventTime time)
        {
            if (window.Contains(time.CoarseInstant))
            {
                starts.TryAdd(time.CoarseInstant, time);
            }
        }

        Add(series.Start);
        foreach (var extra in series.ExtraDates)
        {
            Add(OccurrenceKey.Align(extra, series.Start));
        }

        if (!TryReadRule(series, out var rule))
        {
            return new([.. starts.Values.Take(limits.MaxOccurrences)], ExpansionStatus.RuleUnsupported);
        }

        var status = ExpansionStatus.Complete;
        if (rule is not null)
        {
            foreach (var start in Follow(series.Start, rule, window, budget))
            {
                Add(start);
                if (starts.Count > limits.MaxOccurrences)
                {
                    status = ExpansionStatus.Truncated;
                    break;
                }
            }
        }

        if (starts.Count > limits.MaxOccurrences || budget.IsExhausted)
        {
            status = ExpansionStatus.Truncated;
        }

        return new([.. starts.Values.Take(limits.MaxOccurrences)], status);
    }

    public EventTime? FindLast(RecurrenceInput series, ExpansionLimits limits)
    {
        if (!TryReadRule(series, out var rule) || rule is { Count: null, Until: null })
        {
            return null;
        }

        var last = series.Start;
        foreach (var extra in series.ExtraDates.Select(item => OccurrenceKey.Align(item, series.Start)))
        {
            last = extra.CoarseInstant > last.CoarseInstant ? extra : last;
        }

        if (rule is null)
        {
            return last;
        }

        var budget = new ExpansionBudget(limits, clock);
        var everything = new Interval(series.Start.CoarseInstant, EndOfTime.InUtc().ToInstant());
        foreach (var start in Follow(series.Start, rule, everything, budget))
        {
            last = start.CoarseInstant > last.CoarseInstant ? start : last;
        }

        return budget.IsExhausted ? null : last;
    }

    /// <summary>The number of occurrences of the rule before a given one. Extra dates do not count, excluded ones do.</summary>
    /// <returns>Null if a limit was reached.</returns>
    public int? CountBefore(EventTime seriesStart, RecurrenceRule rule, EventTime occurrence, ExpansionLimits limits)
    {
        var budget = new ExpansionBudget(limits, clock);
        var window = new Interval(seriesStart.CoarseInstant, occurrence.CoarseInstant);
        var count = Follow(seriesStart, rule, window, budget).Prepend(seriesStart)
            .Count(start => start.CoarseInstant < occurrence.CoarseInstant);
        return budget.IsExhausted ? null : count;
    }

    /// <summary>Whether the rule itself yields the start of the series, which counts as an occurrence in any case.</summary>
    public bool StartsWithMatch(EventTime seriesStart, RecurrenceRule rule, ExpansionLimits limits) =>
        RecurrenceEvaluator.Evaluate(rule, seriesStart.Nominal, seriesStart.Kind == TimeKind.Date, null,
            seriesStart.Nominal, new(limits, clock)).FirstOrDefault() == seriesStart.Nominal;

    /// <returns>False if there is a rule that cannot be read.</returns>
    private static bool TryReadRule(RecurrenceInput series, out RecurrenceRule? rule)
    {
        rule = series.RuleTexts.Count == 0 ? null : RecurrenceRule.Parse(series.RuleTexts[0]);
        return series.RuleTexts.Count == 0
            || (rule is not null && !(series.Start.Kind == TimeKind.Date && rule.Frequency < RecurrenceFrequency.Daily));
    }

    /// <summary>
    /// The occurrences after the start, up to COUNT, UNTIL or a little beyond the window. Those before the window may be
    /// missing if they need not be counted.
    /// </summary>
    private static IEnumerable<EventTime> Follow(EventTime start, RecurrenceRule rule, Interval window, ExpansionBudget budget)
    {
        var until = FindUntil(start, rule);
        var end = until is { } last && last < window.End ? last + Duration.Epsilon : window.End;
        if (end <= start.CoarseInstant)
        {
            yield break;
        }

        var from = rule.Count is null && window.Start - Slack > start.CoarseInstant ? ToLocal(start, window.Start - Slack) : (LocalDateTime?)null;
        var to = ToLocal(start, end + Slack);
        var matches = RecurrenceEvaluator.Evaluate(
            rule, start.Nominal, start.Kind == TimeKind.Date, from, to < EndOfTime ? to : EndOfTime, budget);

        // Two local times can be the same instant where the clock jumps. That is one occurrence, not two.
        var recent = new Queue<Instant>([start.CoarseInstant]);
        var count = 1;
        foreach (var match in matches)
        {
            if (count == rule.Count)
            {
                yield break;
            }

            var occurrence = start.WithLocal(match);
            if (occurrence.CoarseInstant >= end || recent.Contains(occurrence.CoarseInstant))
            {
                continue;
            }

            count++;
            recent.Enqueue(occurrence.CoarseInstant);
            if (recent.Count > 8)
            {
                recent.Dequeue();
            }

            yield return occurrence;
        }
    }

    /// <summary>UNTIL as an instant that is comparable with the starts of the series. Inclusive.</summary>
    private static Instant? FindUntil(EventTime start, RecurrenceRule rule)
    {
        if (rule.Until is not { } until)
        {
            return null;
        }

        return (start.Kind, until.Kind) switch
        {
            (TimeKind.Date, _) => until.Date.AtMidnight().InUtc().ToInstant(),

            // A date means the whole day, although it is not allowed for a series with times.
            (_, TimeKind.Date) => start.WithLocal(until.Date.At(new(23, 59, 59))).CoarseInstant,
            (TimeKind.Floating, _) => until.Local.InUtc().ToInstant(),
            (_, TimeKind.Floating) => start.WithLocal(until.Local).CoarseInstant,
            _ => until.Instant!.Value
        };
    }

    private static LocalDateTime ToLocal(EventTime start, Instant instant)
    {
        var limit = EndOfTime.InUtc().ToInstant();
        return start.WithInstant(instant < limit ? instant : limit).Local;
    }
}
