using Cowlook.Core.Calendar;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.TimeZones;

namespace Cowlook.Providers.Dav.Zones;

/// <summary>A zone that exists only as the VTIMEZONE of an object, as Outlook and Exchange write them.</summary>
internal sealed class EmbeddedZone : DateTimeZone
{
    private const int MaxObservances = 100;
    private const int LastYear = 2100;

    /// <summary>A long history has a few rules one after the other. Each costs a look at more than a hundred years.</summary>
    private const int MaxRules = 24;

    // For the whole definition. A real one has two rules with one change a year each. The bounds do not depend on the
    // clock, because a busy machine must not change the time of an event.
    private const int MaxChanges = 10_000;
    private static readonly ExpansionLimits Limits = new(MaxChanges, 1_000, TimeSpan.MaxValue);

    private readonly ZoneInterval[] _intervals;

    private EmbeddedZone(string id, ZoneInterval[] intervals)
        : base(id, intervals.Length == 1, intervals.Min(item => item.WallOffset), intervals.Max(item => item.WallOffset)) =>
        _intervals = intervals;

    public override ZoneInterval GetZoneInterval(Instant instant)
    {
        var low = 0;
        var high = _intervals.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (_intervals[middle].Start <= instant)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return _intervals[low];
    }

    /// <returns>Null if the component defines nothing usable, or more than a clock ever does.</returns>
    public static EmbeddedZone? Read(ContentComponent definition, TimeProvider clock)
    {
        var id = definition.Find("TZID")?.Value ?? "";
        var budget = new ExpansionBudget(Limits, clock);
        var changes = new SortedDictionary<Instant, (Offset Before, Offset After, string Name, bool IsDaylight)>();
        var rules = 0;
        foreach (var observance in definition.Components.Where(item => item.Name is "STANDARD" or "DAYLIGHT").Take(MaxObservances))
        {
            if (observance.Find("RRULE") is not null && ++rules > MaxRules)
            {
                return null;
            }

            var name = observance.Find("TZNAME")?.Text ?? id;
            if (CalendarValues.ReadOffset(observance.Find("TZOFFSETFROM")?.Value) is not { } before
                || CalendarValues.ReadOffset(observance.Find("TZOFFSETTO")?.Value) is not { } after
                || CalendarValues.ReadTime(observance.Find("DTSTART")?.Value ?? "", null) is not { } start)
            {
                continue;
            }

            foreach (var onset in FindOnsets(observance, start, before, budget))
            {
                if (changes.Count == MaxChanges)
                {
                    return null;
                }

                changes[onset.WithOffset(before).ToInstant()] = (before, after, name, observance.Name == "DAYLIGHT");
            }
        }

        if (changes.Count == 0 || budget.IsExhausted)
        {
            return null;
        }

        var intervals = new List<ZoneInterval>();
        var first = changes.First().Value;
        var current = (Offset: first.Before, Name: id, IsDaylight: false);
        Instant? from = null;
        foreach (var (at, change) in changes)
        {
            intervals.Add(CreateInterval(from, at, current));
            (from, current) = (at, (change.After, change.Name, change.IsDaylight));
        }

        intervals.Add(CreateInterval(from, null, current));
        return new(id, [.. intervals]);
    }

    private static ZoneInterval CreateInterval(Instant? start, Instant? end, (Offset Offset, string Name, bool IsDaylight) state) =>
        new(state.Name, start, end, state.Offset, state.IsDaylight ? Offset.FromHours(1) : Offset.Zero);

    /// <summary>Clocks change once a year, on a day of one month such as the last Sunday or the first one from the eighth. Any other rule is a mistake or an attack.</summary>
    private static bool IsPlain(RecurrenceRule rule) => rule is
    {
        Frequency: RecurrenceFrequency.Yearly, YearDays.Count: 0, WeekNumbers.Count: 0, Hours.Count: <= 1, Minutes.Count: <= 1, Seconds.Count: <= 1,
        Weekdays.Count: <= 7, MonthDays.Count: <= 7, SetPositions.Count: <= 1
    } && (rule.Months.Count == 1 || rule is { Months.Count: 0, Weekdays.Count: 0, MonthDays.Count: 0 });

    private static IEnumerable<LocalDateTime> FindOnsets(
        ContentComponent observance, EventTime start, Offset before, ExpansionBudget budget)
    {
        yield return start.Local;
        foreach (var value in observance.FindAll("RDATE").SelectMany(line => line.Value.Split(',')).Take(MaxObservances))
        {
            if (CalendarValues.ReadTime(value, null) is { } extra)
            {
                yield return extra.Local;
            }
        }

        if (observance.Find("RRULE") is not { } line || RecurrenceRule.Parse(line.Value) is not { } rule || !IsPlain(rule))
        {
            yield break;
        }

        // Many definitions begin in 1601. Nothing before 1970 matters to a calendar.
        var from = new LocalDateTime(1969, 1, 1, 0, 0);
        var until = rule.Until is { Kind: TimeKind.Utc } utc ? utc.Instant!.Value.WithOffset(before).LocalDateTime : rule.Until?.Local;
        var to = new LocalDateTime(LastYear, 1, 1, 0, 0);
        var count = 1;
        foreach (var match in RecurrenceEvaluator.Evaluate(
            rule, start.Local, isDate: false, rule.Count is null ? from : null, to, budget))
        {
            if (match > until || match > to || count >= rule.Count)
            {
                yield break;
            }

            if (match != start.Local)
            {
                count++;
                yield return match;
            }
        }
    }
}
