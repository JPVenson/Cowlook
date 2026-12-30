using System.Globalization;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// The part of the calendar that shows events. Pointers are followed by a script, which reports a finished gesture with a single
/// call; nothing here renders while somebody drags (specs/ui-05, section 7.2).
/// </summary>
public sealed partial class CalendarSurface : IAsyncDisposable
{
    /// <summary>The same widths are in calendar.css.</summary>
    private const int GutterWidth = 56, WideGutterWidth = 112;
    private const int ColumnWidth = 88;
    private const int MonthHeadHeight = 32;
    private const int DayNumberHeight = 30;
    private const int LaneHeight = 26;
    private const int WeekHeight = 104;

    private DotNetObjectReference<CalendarSurface>? reference;
    private ScriptModule? module;
    private ElementReference host;
    private int height;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarView View { get; set; }
    [Parameter, EditorRequired] public IReadOnlyList<DateOnly> Days { get; set; } = [];
    [Parameter, EditorRequired] public IReadOnlyList<CalendarItem> Items { get; set; } = [];
    [Parameter, EditorRequired] public CalendarPreferences Preferences { get; set; } = default!;
    [Parameter, EditorRequired] public SurfaceActions Actions { get; set; } = default!;
    [Parameter] public int Month { get; set; }
    [Parameter] public DateTime Now { get; set; }
    [Parameter] public string Label { get; set; } = "";
    [Parameter] public SlotRange? Selection { get; set; }
    [Parameter] public string? SelectedKey { get; set; }

    /// <summary>Calendars that have hours of their own, side by side. Empty if all of them share the same ones.</summary>
    [Parameter] public IReadOnlyList<CalendarSummary> Split { get; set; } = [];

    /// <summary>How many days fit beside each other. Zero until it is known.</summary>
    [Parameter] public int Capacity { get; set; }
    [Parameter] public EventCallback<int> CapacityChanged { get; set; }

    /// <summary>Somebody has chosen an empty time, by a click, a double click or by dragging.</summary>
    [Parameter] public EventCallback<(SlotRange Range, bool IsDouble)> Selected { get; set; }

    /// <summary>Somebody has dragged an event or its end.</summary>
    [Parameter] public EventCallback<EventMove> Moved { get; set; }
    [Parameter] public EventCallback More { get; set; }

    private bool IsMeasured => Capacity > 0;

    private int Lanes => Math.Clamp((Math.Max(WeekHeight, (height - MonthHeadHeight) / Math.Max(1, Days.Count / 7)) - DayNumberHeight) / LaneHeight, 1, 20);

    [JSInvokable]
    public async Task ResizeAsync(int width, int newHeight)
    {
        height = newHeight;
        await CapacityChanged.InvokeAsync(Math.Max(1, (width - (Preferences.SecondZone is null ? GutterWidth : WideGutterWidth)) / ColumnWidth));
        StateHasChanged();
    }

    /// <param name="start">Wall-clock time as in the API.</param>
    /// <param name="calendar">Whose hours these are, or null if they are those of all.</param>
    [JSInvokable]
    public Task SelectAsync(string start, string end, bool isAllDay, bool isDouble, Guid? calendar) =>
        Selected.InvokeAsync((new(CalendarItem.Parse(start), CalendarItem.Parse(end), isAllDay, calendar), isDouble));

    /// <param name="isEnd">Only the end was moved.</param>
    /// <param name="isCopy">The control key was held when it was dropped.</param>
    /// <param name="calendar">In whose hours it was dropped, or null if they are those of all.</param>
    [JSInvokable]
    public Task MoveAsync(string key, int days, int minutes, bool isEnd, bool isCopy, Guid? calendar)
    {
        var by = new TimeSpan(days, 0, minutes, 0);
        if (Items.FirstOrDefault(item => item.Key == key) is not { } item)
        {
            return Task.CompletedTask;
        }

        var move = new EventMove(item, isEnd ? item.Start : item.Start + by, item.End + by, isCopy, calendar == item.Event.CalendarId ? null : calendar);
        return move.IsNone ? Task.CompletedTask : Moved.InvokeAsync(move);
    }

    [JSInvokable]
    public Task MoreAsync() => More.InvokeAsync();

    /// <summary>Brings a time of the day to the top of the hours.</summary>
    public Task ScrollToAsync(double hour) => RunAsync("scrollTo", hour.ToString("0.###", CultureInfo.InvariantCulture));

    /// <summary>Puts the focus on an event, wherever it is drawn now.</summary>
    public Task FocusAsync(string key) => RunAsync("focusEvent", key);

    /// <summary>While an event is moved by keys, the arrows must not scroll.</summary>
    public Task HoldArrowsAsync(bool isHeld) => RunAsync("holdArrows", isHeld);

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("stop", host);
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Calendars/CalendarSurface.razor.js");
            reference = DotNetObjectReference.Create(this);
            if (!await module.RunAsync("start", host, reference))
            {
                // Without the script nothing can be dragged, but everything can be seen and done in the forms.
                await ResizeAsync(1024, 700);
            }
        }
    }

    private Task RunAsync(string function, params object?[] arguments) => module?.RunAsync(function, [host, .. arguments]) ?? Task.CompletedTask;
}
