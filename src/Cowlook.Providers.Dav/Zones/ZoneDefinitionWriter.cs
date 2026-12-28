using System.Globalization;
using Cowlook.Providers.Dav.Calendars;
using Cowlook.Providers.Dav.Recurrence;
using Cowlook.Providers.Dav.Text;
using NodaTime;
using NodaTime.TimeZones;

namespace Cowlook.Providers.Dav.Zones;

/// <summary>
/// Writes a zone of the database as VTIMEZONE. Clock changes that follow a yearly rule become that rule, all others are
/// written one by one.
/// </summary>
internal static class ZoneDefinitionWriter
{
    // The weekdays of the calendar repeat after 28 years. A rule that holds that long holds for good.
    private const int YearsToCheck = 28;

    public static ContentComponent Write(DateTimeZone zone, string id, Instant earliest)
    {
        var component = new ContentComponent("VTIMEZONE");
        component.Add(ContentLine.Create("TZID", id));
        var first = zone.GetZoneInterval(earliest);
        component.Add(CreateObservance(first, first.WallOffset, first.HasStart ? first.IsoLocalStart : new(1970, 1, 1, 0, 0), null));

        var changes = FindChanges(zone, first, earliest.Plus(Duration.FromDays(366 * (YearsToCheck + 12))));
        var regular = FindRegularChanges(changes, earliest);
        foreach (var change in changes.Take(changes.Count - regular.Changes))
        {
            component.Add(CreateObservance(change.Interval, change.Before, change.Local, null));
        }

        foreach (var (change, rule) in regular.Rules)
        {
            component.Add(CreateObservance(change.Interval, change.Before, change.Local, rule));
        }

        return component;
    }

    private static List<Change> FindChanges(DateTimeZone zone, ZoneInterval first, Instant end)
    {
        var changes = new List<Change>();
        var current = first;
        while (current.HasEnd && current.End < end)
        {
            var next = zone.GetZoneInterval(current.End);
            changes.Add(new(next, current.WallOffset, current.End.WithOffset(current.WallOffset).LocalDateTime));
            current = next;
        }

        return changes;
    }

    /// <summary>
    /// Finds the first year from which every change follows a yearly rule.
    /// </summary>
    private static (int Changes, List<(Change First, string Rule)> Rules) FindRegularChanges(List<Change> changes, Instant earliest)
    {
        var firstYear = earliest.InUtc().Year;
        for (var year = firstYear; year <= firstYear + 11; year++)
        {
            var later = changes.Where(change => change.Local.Year >= year && change.Local.Year < year + YearsToCheck).ToList();
            var rules = later.GroupBy(change => (change.Before, change.Interval.WallOffset, change.Interval.Name, change.Local.Month))
                .Select(group => (First: group.First(), Rule: FindRule([.. group]))).ToList();
            if (later.Count != 0 && rules.TrueForAll(item => item.Rule is not null))
            {
                return (changes.Count(change => change.Local.Year >= year), [.. rules.Select(item => (item.First, item.Rule!))]);
            }
        }

        return (0, []);
    }

    /// <returns>Null if the changes do not follow one rule in every year.</returns>
    private static string? FindRule(List<Change> changes)
    {
        var first = changes[0].Local;
        if (changes.Count != YearsToCheck || changes.Any(change => change.Local.TimeOfDay != first.TimeOfDay))
        {
            return null;
        }

        var prefix = string.Create(CultureInfo.InvariantCulture, $"FREQ=YEARLY;BYMONTH={first.Month}");
        var firstDay = changes.Min(change => change.Local.Day);
        var lastDay = changes.Max(change => change.Local.Day);
        if (firstDay == lastDay)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{prefix};BYMONTHDAY={firstDay}");
        }

        if (lastDay - firstDay > 6 || changes.Any(change => change.Local.DayOfWeek != first.DayOfWeek))
        {
            return null;
        }

        var day = RecurrenceRule.FormatDay(first.DayOfWeek);
        if (lastDay == CalendarSystem.Iso.GetDaysInMonth(first.Year, first.Month))
        {
            return $"{prefix};BYDAY=-1{day}";
        }

        return firstDay % 7 == 1
            ? string.Create(CultureInfo.InvariantCulture, $"{prefix};BYDAY={(firstDay / 7) + 1}{day}")
            : string.Create(CultureInfo.InvariantCulture, $"{prefix};BYMONTHDAY={string.Join(',', Enumerable.Range(firstDay, 7))};BYDAY={day}");
    }

    private static ContentComponent CreateObservance(ZoneInterval interval, Offset before, LocalDateTime start, string? rule)
    {
        var component = new ContentComponent(interval.Savings == Offset.Zero ? "STANDARD" : "DAYLIGHT");
        component.Add(ContentLine.Create("DTSTART", CalendarValues.FormatLocal(start)));
        component.Add(ContentLine.Create("TZOFFSETFROM", CalendarValues.FormatOffset(before)));
        component.Add(ContentLine.Create("TZOFFSETTO", CalendarValues.FormatOffset(interval.WallOffset)));
        component.Add(ContentLine.CreateText("TZNAME", interval.Name));
        if (rule is not null)
        {
            component.Add(ContentLine.Create("RRULE", rule));
        }

        return component;
    }

    private sealed record Change(ZoneInterval Interval, Offset Before, LocalDateTime Local);
}
