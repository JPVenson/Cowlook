namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>What the clock says in another place, beside the hours of the calendar.</summary>
public static class SecondZone
{
    /// <summary>The time in the other zone at an hour of a day.</summary>
    /// <param name="zone">IANA id of the zone the calendar is shown in.</param>
    /// <returns>Null if one of the zones is not known here.</returns>
    public static DateTime? Convert(DateOnly day, int hour, string zone, string other)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var from) || !TimeZoneInfo.TryFindSystemTimeZoneById(other, out var to))
        {
            return null;
        }

        var time = day.ToDateTime(new(hour, 0), DateTimeKind.Unspecified);

        // An hour that the clock leaves out shows what follows it.
        return TimeZoneInfo.ConvertTime(from.IsInvalidTime(time) ? time.AddHours(1) : time, from, to);
    }

    /// <summary>The place in the id of a zone, for example "New York".</summary>
    public static string NameOf(string zone) => zone[(zone.LastIndexOf('/') + 1)..].Replace('_', ' ');
}
