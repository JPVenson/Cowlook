using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>The weeks of a month, with as many events per day as there is room for (specs/ui-05, section 6).</summary>
public sealed partial class MonthGrid
{
    [Inject] private ICalendarService Service { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>Whole weeks.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<DateOnly> Days { get; set; } = [];
    [Parameter, EditorRequired] public IReadOnlyList<CalendarItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public CalendarPreferences Preferences { get; set; } = default!;
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;

    /// <summary>The month that is meant. Days of its neighbours are pale.</summary>
    [Parameter, EditorRequired] public int Month { get; set; }

    /// <summary>How many events fit below each other, "more" included.</summary>
    [Parameter] public int Lanes { get; set; } = 3;
    [Parameter] public string Label { get; set; } = "";
    [Parameter] public DateOnly Today { get; set; }
    [Parameter] public SlotRange? Selection { get; set; }
    [Parameter] public string? SelectedKey { get; set; }

    /// <summary>Number of the first column for a day. CSS counts from one, and the weeks may have a column.</summary>
    private int Offset => Preferences.ShowWeekNumbers ? 2 : 1;

    private bool IsSelected(DateOnly day) => Selection is { } range && DateOnly.FromDateTime(range.Start) <= day && day < DateOnly.FromDateTime(range.End);

    private bool IsFirstSelected(DateOnly day) => IsSelected(day) && !IsSelected(day.AddDays(-1));
}
