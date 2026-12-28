namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Stacks bars and chips over a row of days: a week of the month, or the lane of whole days (specs/ui-05, sections 5.5 and 6).</summary>
public sealed class LaneLayout
{
    private LaneLayout(IReadOnlyList<PlacedBar> bars, IReadOnlyList<int> hidden, int laneCount) => (Bars, Hidden, LaneCount) = (bars, hidden, laneCount);

    /// <summary>What is drawn, in the order of the days.</summary>
    public IReadOnlyList<PlacedBar> Bars { get; }

    /// <summary>How many events each day does not show.</summary>
    public IReadOnlyList<int> Hidden { get; }

    /// <summary>How many lanes there are, with one for "more" where it is needed.</summary>
    public int LaneCount { get; }

    /// <param name="days">Ascending. They need not follow each other, as in a work week.</param>
    /// <param name="capacity">How many lanes there is room for, at least one.</param>
    public static LaneLayout Arrange(IEnumerable<CalendarItem> items, IReadOnlyList<DateOnly> days, int capacity)
    {
        var lanes = new List<bool[]>();
        var placed = new List<PlacedBar>();
        foreach (var item in items.Where(item => item.FirstDay <= days[^1] && item.LastDay >= days[0]).Order(Comparer<CalendarItem>.Create(Compare)))
        {
            var (first, last) = (0, days.Count - 1);
            while (first <= last && days[first] < item.FirstDay)
            {
                first++;
            }

            while (last >= first && days[last] > item.LastDay)
            {
                last--;
            }

            if (first > last)
            {
                // It lies on days this row leaves out, such as the weekend of a work week.
                continue;
            }

            var lane = lanes.FindIndex(taken => !taken.AsSpan(first, last - first + 1).Contains(true));
            if (lane < 0)
            {
                lane = lanes.Count;
                lanes.Add(new bool[days.Count]);
            }

            Array.Fill(lanes[lane], true, first, last - first + 1);
            placed.Add(new(item, first, last - first + 1, lane, item.FirstDay < days[first], item.LastDay > days[last]));
        }

        return Limit(placed, days.Count, lanes.Count, Math.Max(1, capacity));
    }

    /// <summary>
    /// A day that is too full keeps its last lane free for "more". That can hide a bar which other days had room for, and then
    /// those have to count it as well.
    /// </summary>
    private static LaneLayout Limit(List<PlacedBar> placed, int dayCount, int laneCount, int capacity)
    {
        var limits = new int[dayCount];
        Array.Fill(limits, capacity);
        var hidden = new int[dayCount];

        // By place in the list, because comparing events by their content would cost more than everything else here.
        var isHidden = new bool[placed.Count];
        bool hasChanged;
        do
        {
            hasChanged = false;
            foreach (var (index, bar) in placed.Index())
            {
                if (isHidden[index] || bar.Lane < Smallest(limits.AsSpan(bar.FirstDay, bar.DayCount)))
                {
                    continue;
                }

                isHidden[index] = hasChanged = true;
                for (var day = bar.FirstDay; day < bar.FirstDay + bar.DayCount; day++)
                {
                    limits[day] = capacity - 1;
                    hidden[day]++;
                }
            }
        }
        while (hasChanged);

        PlacedBar[] drawn = [.. placed.Where((_, index) => !isHidden[index]).OrderBy(bar => bar.FirstDay).ThenBy(bar => bar.Lane)];
        return new(drawn, hidden, Math.Min(laneCount, capacity));
    }

    private static int Smallest(ReadOnlySpan<int> numbers)
    {
        var smallest = numbers[0];
        foreach (var number in numbers)
        {
            smallest = Math.Min(smallest, number);
        }

        return smallest;
    }

    /// <summary>Bars come first, so that they lie on top of each other without gaps.</summary>
    private static int Compare(CalendarItem left, CalendarItem right)
    {
        var order = right.IsBar.CompareTo(left.IsBar);
        order = order != 0 || !left.IsBar ? order : left.FirstDay.CompareTo(right.FirstDay);
        return order != 0 ? order : CalendarItem.Compare(left, right);
    }
}
