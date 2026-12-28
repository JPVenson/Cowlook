using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>One event as the calendar draws it: at the wall-clock times the server has worked out for the display zone.</summary>
/// <param name="Start">In the display zone.</param>
/// <param name="End">Exclusive. Never before the start, even where the clock is set back in between.</param>
/// <param name="Rank">Place of its calendar in the list, which decides between events at the same time.</param>
/// <param name="IsPending">A change is on its way to the server.</param>
public sealed record CalendarItem(EventSummary Event, DateTime Start, DateTime End, int Rank = 0, bool IsPending = false)
{
    private const string Format = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>Tells the occurrences of all events apart.</summary>
    public string Key { get; } = KeyOf(Event.EventId, Event.OccurrenceKey);

    /// <summary>Whether it is drawn as a bar above the hours: whole days, and everything that lasts for a day.</summary>
    public bool IsBar => Event.IsAllDay || End - Start >= TimeSpan.FromDays(1);

    public DateOnly FirstDay => DateOnly.FromDateTime(Start);

    /// <summary>Inclusive. An event that ends at midnight does not reach into the next day.</summary>
    public DateOnly LastDay => DateOnly.FromDateTime(End > Start && End.TimeOfDay == TimeSpan.Zero ? End.AddDays(-1) : End);

    public static CalendarItem From(EventSummary summary, int rank = 0, bool isPending = false)
    {
        var start = Parse(summary.DisplayStart);
        var end = Parse(summary.DisplayEnd);
        return new(summary, start, end < start ? start : end, rank, isPending);
    }

    public static string KeyOf(Guid eventId, string? occurrenceKey) => occurrenceKey is null ? $"{eventId:N}" : $"{eventId:N}-{occurrenceKey}";

    public static DateTime Parse(string displayTime) => DateTime.ParseExact(displayTime, Format, CultureInfo.InvariantCulture);

    public static string Print(DateTime time) => time.ToString(Format, CultureInfo.InvariantCulture);

    public bool IsOn(DateOnly day) => FirstDay <= day && day <= LastDay;

    /// <summary>The order in which events are read out and drawn, whatever order they arrived in.</summary>
    public static int Compare(CalendarItem left, CalendarItem right)
    {
        var order = left.Start.CompareTo(right.Start);
        order = order != 0 ? order : right.End.CompareTo(left.End);
        order = order != 0 ? order : left.Rank.CompareTo(right.Rank);
        return order != 0 ? order : string.CompareOrdinal(left.Key, right.Key);
    }
}
