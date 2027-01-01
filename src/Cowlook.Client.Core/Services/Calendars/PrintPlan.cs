namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Divides days over sheets of paper and decides which hours they need (specs/ui-05, section 4.5).</summary>
public static class PrintPlan
{
    /// <summary>More at once is most likely a mistake in a date.</summary>
    public const int MaxPages = 31;
    private const int MaxMonths = 12;
    private const int MaxListDays = 366;

    /// <summary>One sheet for each day, week or month that the days touch. A list is one, however long it is.</summary>
    /// <param name="to">Inclusive.</param>
    /// <param name="isCut">There would have been more than can be printed at once.</param>
    public static IReadOnlyList<PrintPage> Divide(CalendarView view, DateOnly from, DateOnly to, DayOfWeek firstDay, IReadOnlyList<DayOfWeek> workDays, out bool isCut)
    {
        to = to < from ? from : to;
        if (view == CalendarView.Agenda)
        {
            var count = to.DayNumber - from.DayNumber + 1;
            isCut = count > MaxListDays;
            return [new(from, [.. Enumerable.Range(0, Math.Min(count, MaxListDays)).Select(from.AddDays)])];
        }

        var pages = new List<PrintPage>();
        var max = view == CalendarView.Month ? MaxMonths : MaxPages;
        var day = view switch
        {
            CalendarView.Month => new(from.Year, from.Month, 1),
            CalendarView.Day => from,
            _ => CalendarDays.StartOfWeek(from, firstDay)
        };
        while (day <= to && pages.Count < max)
        {
            pages.Add(new(day, CalendarDays.Of(view, day, firstDay, workDays, 1)));
            day = CalendarDays.Step(view, day, 1, view == CalendarView.Day ? 1 : 7);
        }

        isCut = day <= to;
        return pages;
    }

    /// <summary>The last day that is proposed for a first one: the end of its day, week or month, or four weeks for a list.</summary>
    public static DateOnly EndFrom(CalendarView view, DateOnly from, DayOfWeek firstDay) => view switch
    {
        CalendarView.Day => from,
        CalendarView.Month => new DateOnly(from.Year, from.Month, 1).AddMonths(1).AddDays(-1),
        CalendarView.Agenda => from.AddDays(CalendarDays.AgendaDays - 1),
        _ => CalendarDays.StartOfWeek(from, firstDay).AddDays(6)
    };

    /// <summary>The working hours in full hours, and more if an event begins before or ends after them.</summary>
    /// <returns>The end is exclusive, 24 at most.</returns>
    public static (int First, int Last) ProposeHours(IReadOnlyList<DateOnly> days, IEnumerable<CalendarItem> items, CalendarPreferences preferences)
    {
        var work = days.Where(day => preferences.WorkDays.Contains(day.DayOfWeek)).Select(day => preferences.HoursOn(day.DayOfWeek)).DefaultIfEmpty((Start: preferences.WorkStart, End: preferences.WorkEnd)).ToArray();
        var (first, last) = (work.Min(hours => Minutes(hours.Start)), work.Max(hours => Minutes(hours.End)));
        var timed = items.Where(item => !item.IsBar).ToArray();
        foreach (var day in days)
        {
            foreach (var item in timed.Where(item => item.IsOn(day)))
            {
                var (start, end) = MinutesOn(item, day);
                (first, last) = (Math.Min(first, start), Math.Max(last, Math.Max(end, start + 1)));
            }
        }

        first = Math.Clamp(first / 60, 0, 23);
        return (first, Math.Clamp((last + 59) / 60, first + 1, 24));
    }

    /// <summary>Cuts the events of a day to the hours on the paper, so that the layout of the screen can place them.</summary>
    /// <param name="shortest">No event gets less than this many minutes.</param>
    /// <param name="outside">Those that lie before or after these hours.</param>
    public static IReadOnlyList<CalendarItem> CutToHours(IEnumerable<CalendarItem> items, DateOnly day, int firstHour, int lastHour, int shortest, out IReadOnlyList<CalendarItem> outside)
    {
        var (from, to) = (firstHour * 60, lastHour * 60);
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        var inside = new List<CalendarItem>();
        var others = new List<CalendarItem>();
        foreach (var item in items.Where(item => item.IsOn(day)))
        {
            var (start, end) = MinutesOn(item, day);
            if (start >= to || (end <= from && start < from))
            {
                others.Add(item);
                continue;
            }

            start = Math.Clamp(start, from, Math.Max(from, to - shortest));
            inside.Add(item with { Start = midnight.AddMinutes(start), End = midnight.AddMinutes(Math.Clamp(end, start, to)) });
        }

        outside = others;
        return inside;
    }

    private static (int Start, int End) MinutesOn(CalendarItem item, DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return ((int)Math.Clamp((item.Start - midnight).TotalMinutes, 0, DayLayout.MinutesPerDay), (int)Math.Clamp((item.End - midnight).TotalMinutes, 0, DayLayout.MinutesPerDay));
    }

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;
}
