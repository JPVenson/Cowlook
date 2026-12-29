using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>All events of a day that has more than fit (specs/ui-05, section 6.3).</summary>
public sealed partial class DayPopover
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DateOnly Day { get; set; }

    /// <summary>Only the events of one calendar, or null for all.</summary>
    [Parameter] public Guid? CalendarId { get; set; }
    [Parameter, EditorRequired] public IReadOnlyList<CalendarItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;
    [Parameter] public EventCallback Closed { get; set; }
}
