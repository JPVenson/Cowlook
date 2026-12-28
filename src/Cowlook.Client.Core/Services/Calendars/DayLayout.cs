namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Puts the events of one day side by side where they overlap (specs/ui-05, section 5.7).</summary>
public sealed class DayLayout
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>More events than this at the same time are counted instead of drawn.</summary>
    public const int MaxColumns = 6;

    private DayLayout(IReadOnlyList<PlacedEvent> events, IReadOnlyList<HiddenEvents> hidden) => (Events, Hidden) = (events, hidden);

    public IReadOnlyList<PlacedEvent> Events { get; }

    /// <summary>What did not fit, so that nothing disappears without a word.</summary>
    public IReadOnlyList<HiddenEvents> Hidden { get; }

    /// <param name="items">All events with a time that touch the day, in any order.</param>
    /// <param name="shortest">A card is never drawn shorter than this many minutes, and takes the room for it.</param>
    public static DayLayout Arrange(IEnumerable<CalendarItem> items, DateOnly day, int shortest)
    {
        var segments = items.Where(item => item.IsOn(day)).Order(Comparer<CalendarItem>.Create(CalendarItem.Compare)).Select(item => Cut(item, day, shortest))
            .OrderBy(segment => segment.Start).ThenByDescending(segment => segment.End);
        var events = new List<PlacedEvent>();
        var hidden = new List<HiddenEvents>();
        var cluster = new List<Segment>();
        var clusterEnd = 0;
        foreach (var segment in segments)
        {
            if (cluster.Count > 0 && segment.Start >= clusterEnd)
            {
                Close(cluster, events, hidden);
                cluster.Clear();
                clusterEnd = 0;
            }

            cluster.Add(segment);
            clusterEnd = Math.Max(clusterEnd, segment.End);
        }

        Close(cluster, events, hidden);
        return new(events, hidden);
    }

    private static Segment Cut(CalendarItem item, DateOnly day, int shortest)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        var start = Math.Clamp((int)(item.Start - midnight).TotalMinutes, 0, MinutesPerDay - shortest);
        var end = Math.Clamp((int)(item.End - midnight).TotalMinutes, 0, MinutesPerDay);
        return new(item, start, Math.Max(end, start + shortest));
    }

    /// <summary>Every event goes into the first column that is free again, and widens over columns that stay free beside it.</summary>
    private static void Close(List<Segment> cluster, List<PlacedEvent> events, List<HiddenEvents> hidden)
    {
        var columns = new List<List<Segment>>();
        foreach (var segment in cluster)
        {
            var column = columns.Find(taken => taken[^1].End <= segment.Start);
            if (column is null)
            {
                columns.Add(column = []);
            }

            column.Add(segment);
        }

        var isCrowded = columns.Count > MaxColumns;
        var count = Math.Min(columns.Count, MaxColumns);
        var drawn = isCrowded ? count - 1 : count;
        for (var index = 0; index < drawn; index++)
        {
            foreach (var segment in columns[index])
            {
                var span = 1;
                while (index + span < drawn && columns[index + span].TrueForAll(other => other.End <= segment.Start || other.Start >= segment.End))
                {
                    span++;
                }

                events.Add(new(segment.Item, segment.Start, segment.End, index, span, count));
            }
        }

        if (isCrowded)
        {
            Segment[] rest = [.. columns.Skip(drawn).SelectMany(column => column)];
            hidden.Add(new([.. rest.Select(segment => segment.Item)], rest.Min(segment => segment.Start), rest.Max(segment => segment.End), drawn, count));
        }
    }

    private readonly record struct Segment(CalendarItem Item, int Start, int End);
}
