namespace Cowlook.Client.Core.Services.Calendars;

/// <summary>Looking for an event nobody remembers the day of (specs/ui-05, section 4.4).</summary>
public interface IEventSearchService
{
    event Action? Changed;

    /// <summary>What was typed. Empty if nobody searches.</summary>
    string Text { get; }

    /// <summary>What is still to come, the nearest first.</summary>
    IReadOnlyList<CalendarItem> Upcoming { get; }

    /// <summary>What is over, the latest first.</summary>
    IReadOnlyList<CalendarItem> Past { get; }

    /// <summary>There is no answer yet to what was typed.</summary>
    bool IsSearching { get; }

    bool HasError { get; }

    /// <summary>There are more than are shown.</summary>
    bool IsTruncated { get; }

    /// <summary>Searches at once; the field waits for a pause in typing. The hits before stay until the answer is there. An empty text ends the search.</summary>
    Task SearchAsync(string text);
}
