using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Everything that happens, day by day. The way through the calendar without a grid (specs/ui-05, section 4.3).</summary>
public sealed partial class AgendaList
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<DateOnly> Days { get; set; } = [];
    [Parameter, EditorRequired] public IReadOnlyList<CalendarItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;
    [Parameter] public string Label { get; set; } = "";
    [Parameter] public DateOnly Today { get; set; }
    [Parameter] public string? SelectedKey { get; set; }

    /// <summary>Somebody wants to look further ahead.</summary>
    [Parameter] public EventCallback More { get; set; }

    private IReadOnlyList<(DateOnly Day, IReadOnlyList<CalendarItem> Items)> Entries { get; set; } = [];

    protected override void OnParametersSet() => Entries =
        [.. Days.Select(day => (day, (IReadOnlyList<CalendarItem>)[.. Items.Where(item => item.IsOn(day)).OrderByDescending(item => item.IsBar)])).Where(entry => entry.Item2.Count > 0 || entry.day == Today)];

    private static DateTime? Starts(CalendarItem item, DateOnly day) => item.Event.IsAllDay || item.FirstDay != day ? null : item.Start;

    private static DateTime? Ends(CalendarItem item, DateOnly day) => item.Event.IsAllDay || item.LastDay != day || item.End == item.Start ? null : item.End;

    private string Heading(DateOnly day) => (day.DayNumber - Today.DayNumber) switch
    {
        0 => $"{Text["Calendar.Today"]}, {Text.Date(day, "weekdayDay")}",
        1 => $"{Text["Calendar.Tomorrow"]}, {Text.Date(day, "weekdayDay")}",
        _ => Text.Date(day, day.Year == Today.Year ? "weekdayDay" : "long")
    };
}
