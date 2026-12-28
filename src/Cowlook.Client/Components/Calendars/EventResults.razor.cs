using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>What was found, in place of the days (specs/ui-05, section 4.4). An event works here as it does in the calendar.</summary>
public sealed partial class EventResults
{
    [Inject] private IEventSearchService Search { get; set; } = default!;
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;
    [Parameter] public DateOnly Today { get; set; }
    [Parameter] public string? SelectedKey { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private IEnumerable<(string Heading, IReadOnlyList<CalendarItem> Items)> Groups =>
        new[] { ("Calendar.ComingUp", Search.Upcoming), ("Calendar.Earlier", Search.Past) }.Where(group => group.Item2.Count > 0);

    private string Note
    {
        get
        {
            var count = Search.Upcoming.Count + Search.Past.Count;
            return count > 0 ? Search.IsTruncated ? Text.Say("FoundMany", count) : "" : Search.IsSearching ? Text["Calendar.Searching"] : Search.HasError ? "" : Text["Calendar.FoundNothing"];
        }
    }
}
