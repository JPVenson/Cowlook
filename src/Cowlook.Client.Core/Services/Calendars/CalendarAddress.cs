using System.Globalization;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What an address of the calendar inside the application stands for (architecture/11, section 4.4).</summary>
/// <param name="View">Null for the view the person used last, at today.</param>
/// <param name="EventId">An event to show on its day, or to open if there is an <paramref name="Edit"/>.</param>
/// <param name="Edit">The scope to open the form with, or <c>view</c> to read everything. Null for the panel beside the event.</param>
/// <param name="IsNew">The form for a new event, at <paramref name="Start"/> if there is one.</param>
public sealed record CalendarAddress(
    CalendarView? View = null, DateOnly Date = default, int DayCount = 1, Guid? EventId = null, string? OccurrenceKey = null, string? Edit = null,
    bool IsNew = false, DateTime? Start = null, DateTime? End = null)
{
    private const string Root = "calendar";

    public static string Of(CalendarView view, DateOnly date, int dayCount = 1) =>
        $"{Root}/{view.ToString().ToLowerInvariant()}/{EventTimes.Print(date)}{(view == CalendarView.Day && dayCount > 1 ? string.Create(CultureInfo.InvariantCulture, $"?days={dayCount}") : "")}";

    public static string Of(Guid eventId, string? occurrenceKey, string? edit = null)
    {
        string?[] query = [occurrenceKey is null ? null : $"occ={Uri.EscapeDataString(occurrenceKey)}", edit is null ? null : $"edit={edit}"];
        var text = string.Join('&', query.Where(part => part is not null));
        return $"{Root}/event/{eventId}{(text.Length == 0 ? "" : $"?{text}")}";
    }

    /// <summary>The form for a new event at this time.</summary>
    public static string ForNewEvent(DateTime start, DateTime end) => $"{Root}/event/new?start={CalendarItem.Print(start)}&end={CalendarItem.Print(end)}";

    /// <param name="address">Relative to the root of the application.</param>
    /// <returns>Null if it belongs to another part of the application. An address nobody understands opens the calendar at today.</returns>
    public static CalendarAddress? Parse(string address)
    {
        var parts = address.Split('#')[0].Split('?', 2);
        var path = parts[0].TrimEnd('/').Split('/');
        if (path[0] != Root)
        {
            return null;
        }

        var query = (parts.Length < 2 ? [] : parts[1].Split('&')).Select(pair => pair.Split('=', 2)).Where(pair => pair.Length == 2)
            .GroupBy(pair => pair[0]).ToDictionary(group => group.Key, group => Uri.UnescapeDataString(group.First()[1]));
        return path switch
        {
            [_, "event", "new"] => new(IsNew: true, Start: ReadTime("start"), End: ReadTime("end")),
            [_, "event", var id] when Guid.TryParse(id, out var eventId) => new(EventId: eventId, OccurrenceKey: query.GetValueOrDefault("occ"), Edit: query.GetValueOrDefault("edit")),
            [_, var name, var text] when name.Length > 0 && char.IsAsciiLetter(name[0]) && Enum.TryParse<CalendarView>(name, ignoreCase: true, out var view)
                && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) =>
                new(view, date, int.TryParse(query.GetValueOrDefault("days"), CultureInfo.InvariantCulture, out var days) ? Math.Clamp(days, 1, 7) : 1),
            _ => new()
        };

        DateTime? ReadTime(string key) => DateTime.TryParseExact(query.GetValueOrDefault(key), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    }
}
