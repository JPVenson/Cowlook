namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What becomes of a time in the nights in which the clocks change. The server decides in the same way (specs/ui-05, section 5.6).</summary>
public static class ClockChanges
{
    /// <returns>The time that is meant instead of one the clocks leave out, or null if the time exists.</returns>
    public static DateTime? FindInstead(DateTime local, string zoneId)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) || !zone.IsInvalidTime(local))
        {
            return null;
        }

        // As if the clocks had not changed yet.
        var instant = DateTime.SpecifyKind(local - zone.GetUtcOffset(local.AddDays(-1)), DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(instant, zone);
    }

    /// <summary>Puts times that do not exist where they are meant. An end that would then come before its start keeps its distance instead.</summary>
    public static (DateTime Start, DateTime End) Settle(DateTime start, DateTime end, string zoneId)
    {
        var (from, to) = (FindInstead(start, zoneId) ?? start, FindInstead(end, zoneId) ?? end);
        return (from, end > start && to <= from ? from + (end - start) : to);
    }

    /// <summary>Whether the clocks show a time twice. The first one is meant.</summary>
    public static bool IsTwice(DateTime local, string zoneId) => TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone) && zone.IsAmbiguousTime(local);
}
