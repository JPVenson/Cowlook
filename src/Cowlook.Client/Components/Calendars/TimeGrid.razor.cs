using System.Globalization;
using Cowlook.Client.Core.Services;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>One to seven days with their hours. Every day has 24 of them, also when the clock is changed (specs/ui-05, section 5).</summary>
public sealed partial class TimeGrid
{
    private const int MaxLanes = 4;
    private const int CardHeight = 24;

    [Inject] private ICalendarService Service { get; set; } = default!;
    [Inject] private IAccountService Accounts { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public IReadOnlyList<DateOnly> Days { get; set; } = [];
    [Parameter, EditorRequired] public IReadOnlyList<CalendarItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public CalendarPreferences Preferences { get; set; } = default!;
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;
    [Parameter] public string Label { get; set; } = "";

    /// <summary>The calendar these hours belong to, or null if all of them share the same ones. Then something around it scrolls.</summary>
    [Parameter] public CalendarSummary? Of { get; set; }

    /// <summary>Lanes for whole days that are there in any case, so that the hours of several calendars begin at the same height.</summary>
    [Parameter] public int LaneCount { get; set; } = 1;

    /// <summary>In the display zone, like everything here.</summary>
    [Parameter] public DateTime Now { get; set; }
    [Parameter] public SlotRange? Selection { get; set; }
    [Parameter] public string? SelectedKey { get; set; }

    private LaneLayout Lane { get; set; } = LaneLayout.Arrange([], [], 1);
    private IReadOnlyList<CalendarItem> Timed { get; set; } = [];
    private DateOnly Today => DateOnly.FromDateTime(Now);
    private int HourHeight => HeightOf(Preferences.SlotMinutes);
    private int SlotsPerHour => 60 / Preferences.StepMinutes;

    /// <summary>How many minutes the smallest card stands for.</summary>
    private int Shortest => (int)Math.Ceiling(CardHeight * 60.0 / HourHeight);

    /// <summary>How many lanes a grid needs for the whole days among its events.</summary>
    public static int CountLanes(IEnumerable<CalendarItem> items, IReadOnlyList<DateOnly> days) => LaneLayout.Arrange(items.Where(item => item.IsBar), days, MaxLanes).LaneCount;

    public static int HeightOf(int slotMinutes) => slotMinutes switch { 60 => 48, 15 => 128, 10 => 168, 6 => 240, 5 => 288, _ => 80 };

    protected override void OnParametersSet()
    {
        Lane = LaneLayout.Arrange(Items.Where(item => item.IsBar), Days, MaxLanes);
        Timed = [.. Items.Where(item => !item.IsBar)];
    }

    private static int Minutes(TimeOnly time) => (time.Hour * 60) + time.Minute;

    private static string Hours(int minutes) => (minutes / 60.0).ToString("0.####", CultureInfo.InvariantCulture);

    private static string Span(int start, int end) => $"inset-block-start: calc(var(--cl-hour) * {Hours(start)}); block-size: calc(var(--cl-hour) * {Hours(end - start)} - 1px);";

    private static string Across(int column, int span, int count) => string.Create(CultureInfo.InvariantCulture,
        $"inset-inline-start: {100.0 * column / count:0.###}%; inline-size: calc({100.0 * span / count:0.###}% - 2px);");

    private static int EndOn(DateOnly day, DateTime end) => DateOnly.FromDateTime(end) > day ? DayLayout.MinutesPerDay : Minutes(TimeOnly.FromDateTime(end));

    private bool IsSelected(DateOnly day) => Selection is { IsAllDay: true } range && DateOnly.FromDateTime(range.Start) <= day && day < DateOnly.FromDateTime(range.End);

    private bool IsFirstSelected(DateOnly day) => IsSelected(day) && !IsSelected(day.AddDays(-1));
}
