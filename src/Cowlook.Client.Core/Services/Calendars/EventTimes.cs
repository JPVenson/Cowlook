using System.Globalization;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>
/// Times of events as the API writes them. Nothing here converts between time zones: a moved time stays in its zone, and the
/// server says where that is on the screen.
/// </summary>
public static class EventTimes
{
    public static EventTime At(DateTime local, string zone) => new("zoned", CalendarItem.Print(local), zone);

    public static EventTime On(DateOnly date) => new("date", Date: date);

    /// <summary>Moves a time by what somebody saw on the screen.</summary>
    /// <param name="shown">The new wall-clock time in the display zone, for times that have no zone of their own.</param>
    public static EventTime Shift(EventTime time, TimeSpan by, DateTime shown, string zone) => time switch
    {
        { Kind: "date", Date: { } date } => On(date.AddDays((int)Math.Round(by.TotalDays))),
        { Kind: "zoned", Local: { } local, Zone: { } own } => At(CalendarItem.Parse(local) + by, own),
        _ => At(shown, zone)
    };

    /// <summary>The instant a window begins at, with a day to spare in every zone. What is too much is left out by its display time.</summary>
    public static DateTimeOffset Before(DateOnly day) => new(day.AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>The counterpart of <see cref="Before"/> for the end of a window.</summary>
    public static DateTimeOffset After(DateOnly day) => new(day.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <summary>For the address bar and for tests.</summary>
    public static string Print(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
