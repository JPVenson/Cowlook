using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>The days of a task as the person at this device sees them.</summary>
public static class TaskDates
{
    private const string LocalFormat = "yyyy-MM-ddTHH:mm:ss";

    /// <summary>The day on which a time lies here.</summary>
    public static DateOnly? DayOf(EventTime? time, TimeZoneInfo zone) => time?.Date ?? (LocalOf(time, zone) is { } local ? DateOnly.FromDateTime(local) : null);

    /// <summary>Wall-clock time here, or null for a whole day.</summary>
    public static DateTime? LocalOf(EventTime? time, TimeZoneInfo zone) => time switch
    {
        { Utc: { } instant } => TimeZoneInfo.ConvertTime(instant, zone).DateTime,
        { Local: { } local } => DateTime.ParseExact(local, LocalFormat, CultureInfo.InvariantCulture),
        _ => null
    };

    /// <summary>The Monday after today.</summary>
    public static DateOnly NextWeek(DateOnly today) => today.AddDays(1 + (7 - (int)today.DayOfWeek) % 7);

    /// <summary>The heading under which Planned shows a day: <c>overdue</c>, <c>today</c>, <c>tomorrow</c>, <c>week</c> (until Sunday) or <c>later</c>.</summary>
    public static string GroupOf(DateOnly day, DateOnly today) =>
        day < today ? "overdue" : day == today ? "today" : day == today.AddDays(1) ? "tomorrow" : day < NextWeek(today) ? "week" : "later";

    /// <summary>
    /// The due date for a day. Another program may have given the task times. Then the time of day stays, because start and due
    /// have to be of one kind.
    /// </summary>
    public static EventTime ToDue(DateOnly day, EventTime? due, EventTime? start, TimeZoneInfo zone) => (due ?? start) switch
    {
        { Kind: "utc" } time => new("zoned", Join(day, LocalOf(time, zone)), zone.Id),
        { Kind: "zoned" or "floating", Local: { } local } time => new(time.Kind, Join(day, DateTime.ParseExact(local, LocalFormat, CultureInfo.InvariantCulture)), time.Zone),
        _ => new("date", Date: day)
    };

    private static string Join(DateOnly day, DateTime? time) => day.ToDateTime(TimeOnly.FromDateTime(time ?? default)).ToString(LocalFormat, CultureInfo.InvariantCulture);
}
