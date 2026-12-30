using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Who is free at a time, and when everybody is. It knows only what the server has told, and people of other servers are left out.</summary>
/// <param name="people">As the server has answered.</param>
/// <param name="until">The last day the answer covers.</param>
/// <param name="own">The event itself as it is stored. Everybody who takes part is busy then, which is no reason against it.</param>
public sealed class BusyPlan(IReadOnlyList<PersonBusyTimes> people, DateOnly until, (DateTime Start, DateTime End)? own = null)
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(30);

    private readonly Dictionary<string, List<(DateTime Start, DateTime End)>?> _people = people.ToDictionary(
        person => person.Address, person => person.IsKnown ? Read(person, own) : null, StringComparer.OrdinalIgnoreCase);

    /// <summary>Null for somebody nobody knows anything about.</summary>
    public IReadOnlyList<(DateTime Start, DateTime End)>? PeriodsOf(string address) => _people.GetValueOrDefault(address);

    public bool IsBusy(string address, DateTime start, DateTime end) => PeriodsOf(address)?.Any(period => period.Start < end && period.End > start) == true;

    /// <summary>The next time within working hours at which nobody is busy.</summary>
    /// <param name="from">Nothing before it is proposed.</param>
    /// <returns>Null if there is none in the time that is known, or the event is longer than a working day.</returns>
    public DateTime? FindFree(DateTime from, TimeSpan length, CalendarPreferences preferences)
    {
        for (var day = DateOnly.FromDateTime(from); day <= until; day = day.AddDays(1))
        {
            if (!preferences.WorkDays.Contains(day.DayOfWeek))
            {
                continue;
            }

            var hours = preferences.HoursOn(day.DayOfWeek);
            var end = day.ToDateTime(hours.End);
            for (var start = day.ToDateTime(hours.Start); start + length <= end; start += Step)
            {
                if (start >= from && _people.Keys.All(person => !IsBusy(person, start, start + length)))
                {
                    return start;
                }
            }
        }

        return null;
    }

    private static List<(DateTime Start, DateTime End)> Read(PersonBusyTimes person, (DateTime Start, DateTime End)? own)
    {
        var periods = person.Periods.Select(period => (CalendarItem.Parse(period.Start), CalendarItem.Parse(period.End))).ToList();

        // Only once. Whoever has something else at the very same time is busy.
        if (own is { } stored)
        {
            periods.Remove(stored);
        }

        return periods;
    }
}
