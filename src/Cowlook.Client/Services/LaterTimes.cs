namespace Cowlook.Client.Services;

/// <summary>The usual moments for "not now": for sending later and for seeing a message again.</summary>
internal static class LaterTimes
{
    /// <returns>Resource keys and times. Those that make no sense at the present hour are left out.</returns>
    public static IReadOnlyList<(string Label, DateTimeOffset Time)> Create(DateTimeOffset now, bool includesHours)
    {
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var monday = today.AddDays(((int)DayOfWeek.Monday - (int)now.DayOfWeek + 7) % 7 is var days and > 0 ? days : 7);
        var saturday = today.AddDays(((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7);
        var result = new List<(string, DateTimeOffset)>();
        if (includesHours && now.Hour < 20)
        {
            // Full hours are easier to remember.
            result.Add(("LaterToday", At(today, now.Hour + 3)));
        }

        if (now.Hour < 17)
        {
            result.Add(("ThisEvening", At(today, 18)));
        }

        result.Add(("TomorrowMorning", At(tomorrow, 8)));
        if (includesHours && saturday > tomorrow)
        {
            result.Add(("ThisWeekend", At(saturday, 9)));
        }

        if (monday != tomorrow)
        {
            result.Add(("MondayMorning", At(monday, 8)));
        }

        return result;
    }

    private static DateTimeOffset At(DateTime day, int hour) => new(day.AddHours(hour), TimeZoneInfo.Local.GetUtcOffset(day.AddHours(hour)));
}
