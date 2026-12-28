using NodaTime;
using NodaTime.Calendars;

namespace Cowlook.Providers.Dav.Recurrence;

/// <summary>
/// Computes the matches of a rule in wall-clock time. It knows neither COUNT and UNTIL nor zones: those belong to the
/// expander. The matches come in order and never before the start.
/// </summary>
internal sealed class RecurrenceEvaluator
{
    private const int SecondsPerDay = 86_400;
    private static readonly LocalDate Epoch = new(1970, 1, 1);

    /// <summary>Far enough from the end of the calendar that no computation can leave it.</summary>
    private static readonly LocalDate LastDate = new(9990, 1, 1);

    private readonly RecurrenceRule _rule;
    private readonly LocalDateTime _start;
    private readonly IWeekYearRule _weeks;
    private readonly HashSet<int> _months;
    private readonly HashSet<int> _hours;
    private readonly HashSet<int> _minutes;

    /// <summary>Seconds of the day at which a matching day has occurrences. Only for daily and longer frequencies.</summary>
    private readonly int[] _timesOfDay;

    private readonly long _lastPeriod;

    private RecurrenceEvaluator(RecurrenceRule rule, LocalDateTime start, bool isDate)
    {
        _rule = rule;
        _start = start;
        _weeks = WeekYearRules.ForMinDaysInFirstWeek(4, rule.WeekStart);
        _months = [.. rule.Months];
        _hours = [.. rule.Hours];
        _minutes = [.. rule.Minutes];
        _lastPeriod = FindPeriod(LastDate);
        _timesOfDay = isDate
            ? [0]
            : [.. from hour in OrDefault(rule.Hours, start.Hour)
                  from minute in OrDefault(rule.Minutes, start.Minute)
                  from second in OrDefault(rule.Seconds, start.Second)
                  select (hour * 3600) + (minute * 60) + second];
    }

    /// <param name="from">Matches before it may be left out, so that a distant window needs few steps.</param>
    /// <param name="to">The evaluation ends with the first period after it.</param>
    public static IEnumerable<LocalDateTime> Evaluate(
        RecurrenceRule rule, LocalDateTime start, bool isDate, LocalDateTime? from, LocalDateTime to, ExpansionBudget budget)
    {
        if (isDate && rule.Frequency < RecurrenceFrequency.Daily)
        {
            return [];
        }

        var evaluator = new RecurrenceEvaluator(rule, start, isDate);
        var matches = rule.Frequency < RecurrenceFrequency.Daily
            ? evaluator.EvaluateTimes(from ?? start, to, budget)
            : evaluator.EvaluateDays(from ?? start, to, budget);
        return matches.Where(match => match >= start);
    }

    private static IReadOnlyList<int> OrDefault(IReadOnlyList<int> values, int fallback) => values.Count == 0 ? [fallback] : values;

    private IEnumerable<LocalDateTime> EvaluateDays(LocalDateTime from, LocalDateTime to, ExpansionBudget budget)
    {
        var step = Math.Max(0, FindPeriod(from.Date) / _rule.Interval - 1);
        while (true)
        {
            var (periodStart, days) = FindDays(step * _rule.Interval);
            if (periodStart is null || periodStart > to.Date)
            {
                yield break;
            }

            var hasMatch = false;
            foreach (var match in Select(days.Count * _timesOfDay.Length, index =>
                days[index / _timesOfDay.Length].AtMidnight().PlusSeconds(_timesOfDay[index % _timesOfDay.Length])))
            {
                hasMatch = true;
                yield return match;
                if (!budget.Hit())
                {
                    yield break;
                }
            }

            if (!hasMatch && !budget.Miss())
            {
                yield break;
            }

            step++;
            if (_rule.Frequency == RecurrenceFrequency.Daily && _months.Count != 0 && !_months.Contains(periodStart.Value.Month))
            {
                // A rule for one month of the year does not have to try every day of the others.
                var nextMonth = periodStart.Value.With(DateAdjusters.StartOfMonth).PlusMonths(1);
                step = Math.Max(step, DivideUp(Period.DaysBetween(_start.Date, nextMonth), _rule.Interval));
            }
        }
    }

    /// <summary>The number of the period that contains a date, counted from the period of the start.</summary>
    private long FindPeriod(LocalDate date) => Math.Max(0, _rule.Frequency switch
    {
        RecurrenceFrequency.Yearly => YearOf(date) - YearOf(_start.Date),
        RecurrenceFrequency.Monthly => ((date.Year - _start.Year) * 12) + date.Month - _start.Month,
        RecurrenceFrequency.Weekly => Period.DaysBetween(StartOfWeek(_start.Date), date) / 7,
        _ => Period.DaysBetween(_start.Date, date)
    });

    /// <summary>The first day of a period and its matching days, or nothing at the end of the calendar.</summary>
    private (LocalDate? Start, List<LocalDate> Days) FindDays(long period)
    {
        if (period > _lastPeriod)
        {
            return (null, []);
        }

        var start = _rule.Frequency switch
        {
            RecurrenceFrequency.Yearly => FirstOfYear(YearOf(_start.Date) + (int)period),
            RecurrenceFrequency.Monthly => _start.Date.With(DateAdjusters.StartOfMonth).PlusMonths((int)period),
            RecurrenceFrequency.Weekly => StartOfWeek(_start.Date).PlusWeeks((int)period),
            _ => _start.Date.PlusDays((int)period)
        };
        var end = _rule.Frequency switch
        {
            RecurrenceFrequency.Yearly => FirstOfYear(YearOf(start) + 1),
            RecurrenceFrequency.Monthly => start.PlusMonths(1),
            RecurrenceFrequency.Weekly => start.PlusDays(7),
            _ => start.PlusDays(1)
        };
        var days = new List<LocalDate>();
        for (var date = start; date < end; date = date.PlusDays(1))
        {
            if (_months.Count != 0 && !_months.Contains(date.Month))
            {
                date = date.With(DateAdjusters.EndOfMonth);
            }
            else if (IsMatch(date) && IsDefaultMatch(date))
            {
                days.Add(date);
            }
        }

        return (start, days);
    }

    /// <summary>With BYWEEKNO a year is a year of whole weeks, so that its first and last week stay in one piece.</summary>
    private int YearOf(LocalDate date) => _rule.WeekNumbers.Count == 0 ? date.Year : _weeks.GetWeekYear(date);

    private LocalDate FirstOfYear(int year) => _rule.WeekNumbers.Count == 0
        ? new(year, 1, 1)
        : _weeks.GetLocalDate(year, 1, _rule.WeekStart);

    private LocalDate StartOfWeek(LocalDate date) =>
        date.DayOfWeek == _rule.WeekStart ? date : date.Previous(_rule.WeekStart);

    /// <summary>Applies the parts of the rule that name days.</summary>
    private bool IsMatch(LocalDate date) =>
        (_rule.YearDays.Count == 0
            || Contains(_rule.YearDays, date.DayOfYear, CalendarSystem.Iso.GetDaysInYear(date.Year)))
        && (_rule.MonthDays.Count == 0
            || Contains(_rule.MonthDays, date.Day, CalendarSystem.Iso.GetDaysInMonth(date.Year, date.Month)))
        && (_rule.WeekNumbers.Count == 0
            || Contains(_rule.WeekNumbers, _weeks.GetWeekOfWeekYear(date), _weeks.GetWeeksInWeekYear(_weeks.GetWeekYear(date))))
        && (_rule.Weekdays.Count == 0 || _rule.Weekdays.Any(rule => IsMatch(rule, date)));

    /// <summary>What the rule leaves open follows the start: its weekday, its day of the month, its month.</summary>
    private bool IsDefaultMatch(LocalDate date)
    {
        if (_rule.Frequency == RecurrenceFrequency.Yearly && _rule.MonthDays.Count != 0
            && _months.Count == 0 && _rule.YearDays.Count == 0 && _rule.WeekNumbers.Count == 0)
        {
            return date.Month == _start.Month;
        }

        if (_rule.Weekdays.Count != 0 || _rule.MonthDays.Count != 0 || _rule.YearDays.Count != 0)
        {
            return true;
        }

        return _rule.Frequency switch
        {
            RecurrenceFrequency.Yearly when _rule.WeekNumbers.Count != 0 => date.DayOfWeek == _start.DayOfWeek,
            RecurrenceFrequency.Yearly => date.Day == _start.Day && (_months.Count != 0 || date.Month == _start.Month),
            RecurrenceFrequency.Monthly => date.Day == _start.Day,
            RecurrenceFrequency.Weekly => date.DayOfWeek == _start.DayOfWeek,
            _ => true
        };
    }

    private bool IsMatch(WeekdayRule rule, LocalDate date)
    {
        if (rule.Day != date.DayOfWeek)
        {
            return false;
        }

        var isInMonth = _rule.Frequency == RecurrenceFrequency.Monthly
            || (_rule.Frequency == RecurrenceFrequency.Yearly && _months.Count != 0);
        var isInYear = _rule.Frequency == RecurrenceFrequency.Yearly && _rule.WeekNumbers.Count == 0;
        if (rule.Position == 0 || !(isInMonth || isInYear))
        {
            // A position means nothing for shorter periods. It is ignored, like other programs do.
            return true;
        }

        var (day, length) = isInMonth
            ? (date.Day, CalendarSystem.Iso.GetDaysInMonth(date.Year, date.Month))
            : (date.DayOfYear, CalendarSystem.Iso.GetDaysInYear(date.Year));
        return rule.Position > 0 ? (day + 6) / 7 == rule.Position : (length - day) / 7 == -rule.Position - 1;
    }

    private static bool Contains(IReadOnlyList<int> values, int position, int length) =>
        values.Any(value => value == position || value + length + 1 == position);

    /// <summary>Applies BYSETPOS to the matches of one period, which are given by their number.</summary>
    private IEnumerable<LocalDateTime> Select(int count, Func<int, LocalDateTime> match)
    {
        var indexes = _rule.SetPositions.Count == 0
            ? Enumerable.Range(0, count)
            : _rule.SetPositions.Select(position => position > 0 ? position - 1 : count + position)
                .Where(index => index >= 0 && index < count).Distinct().Order();
        return indexes.Select(match);
    }

    private IEnumerable<LocalDateTime> EvaluateTimes(LocalDateTime from, LocalDateTime to, ExpansionBudget budget)
    {
        var unit = _rule.Frequency switch { RecurrenceFrequency.Hourly => 3600, RecurrenceFrequency.Minutely => 60, _ => 1 };
        var length = (long)unit * _rule.Interval;
        var origin = ToSeconds(_start) / unit * unit;
        var last = ToSeconds(to);
        var step = Math.Max(0, (ToSeconds(from) - origin) / length - 1);
        while (origin + (step * length) is var current && current <= last)
        {
            var time = FromSeconds(current);
            if (FindNextCandidate(time) is { } next)
            {
                if (!budget.Miss())
                {
                    yield break;
                }

                step = Math.Max(step + 1, DivideUp(ToSeconds(next) - origin, length));
                continue;
            }

            var offsets = FindOffsets(time);
            var hasMatch = false;
            foreach (var match in Select(offsets.Length, index => time.PlusSeconds(offsets[index])))
            {
                hasMatch = true;
                yield return match;
                if (!budget.Hit())
                {
                    yield break;
                }
            }

            if (!hasMatch && !budget.Miss())
            {
                yield break;
            }

            step++;
        }
    }

    /// <returns>Null if the period can match, otherwise the first time at which that is possible again.</returns>
    private LocalDateTime? FindNextCandidate(LocalDateTime time)
    {
        if (_months.Count != 0 && !_months.Contains(time.Month))
        {
            return time.Date.With(DateAdjusters.StartOfMonth).PlusMonths(1).AtMidnight();
        }

        if (!IsMatch(time.Date))
        {
            return time.Date.PlusDays(1).AtMidnight();
        }

        if (_hours.Count != 0 && !_hours.Contains(time.Hour))
        {
            return time.Date.AtMidnight().PlusHours(time.Hour + 1);
        }

        return _rule.Frequency != RecurrenceFrequency.Hourly && _minutes.Count != 0 && !_minutes.Contains(time.Minute)
            ? time.Date.AtMidnight().PlusHours(time.Hour).PlusMinutes(time.Minute + 1)
            : null;
    }

    /// <summary>The matches inside one hour, minute or second, as seconds from its beginning.</summary>
    private int[] FindOffsets(LocalDateTime time) => _rule.Frequency switch
    {
        RecurrenceFrequency.Hourly =>
            [.. from minute in OrDefault(_rule.Minutes, _start.Minute)
                from second in OrDefault(_rule.Seconds, _start.Second)
                select (minute * 60) + second],
        RecurrenceFrequency.Minutely => [.. OrDefault(_rule.Seconds, _start.Second)],
        _ => _rule.Seconds.Count == 0 || _rule.Seconds.Contains(time.Second) ? [0] : []
    };

    private static long ToSeconds(LocalDateTime time) =>
        ((long)Period.DaysBetween(Epoch, time.Date) * SecondsPerDay) + (time.TimeOfDay.TickOfDay / NodaConstants.TicksPerSecond);

    private static LocalDateTime FromSeconds(long seconds)
    {
        var days = Math.DivRem(seconds, SecondsPerDay, out var rest);
        return rest < 0
            ? Epoch.PlusDays((int)days - 1).AtMidnight().PlusSeconds(rest + SecondsPerDay)
            : Epoch.PlusDays((int)days).AtMidnight().PlusSeconds(rest);
    }

    private static long DivideUp(long value, long divisor) => (value + divisor - 1) / divisor;
}
