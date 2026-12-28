using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>A small month to jump to a day. It is one stop for the Tab key, the arrows go on from there (specs/ui-05, section 3.4).</summary>
public sealed partial class MonthNavigator
{
    private readonly Dictionary<DateOnly, ElementReference> buttons = [];
    private DateOnly month, cursor;
    private DateOnly? followed;
    private bool showsMonths, focusesCursor;

    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary>The day the calendar stands on.</summary>
    [Parameter, EditorRequired] public DateOnly Date { get; set; }
    [Parameter] public DateOnly Today { get; set; }
    [Parameter] public DayOfWeek FirstDay { get; set; }
    [Parameter] public bool ShowsWeeks { get; set; }

    /// <summary>The days on the screen, which are marked.</summary>
    [Parameter] public IReadOnlyList<DateOnly> Visible { get; set; } = [];
    [Parameter] public EventCallback<DateOnly> Picked { get; set; }

    /// <summary>Always six weeks, so that nothing jumps when somebody pages.</summary>
    private IEnumerable<DateOnly> Days => Enumerable.Range(0, 42).Select(CalendarDays.StartOfWeek(month, FirstDay).AddDays);

    protected override void OnParametersSet()
    {
        if (followed != Date)
        {
            // Paging here moves nothing else. Moving the calendar pages here.
            (followed, cursor, month) = (Date, Date, new(Date.Year, Date.Month, 1));
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusesCursor && buttons.TryGetValue(cursor, out var button))
        {
            focusesCursor = false;
            await button.FocusAsync();
        }
    }

    private void Page(int direction)
    {
        month = showsMonths ? month.AddYears(direction) : month.AddMonths(direction);
        cursor = month;
    }

    private Task PickAsync(DateOnly day)
    {
        cursor = day;
        return Picked.InvokeAsync(day);
    }

    private Task HandleKeyAsync(KeyboardEventArgs args)
    {
        if (showsMonths)
        {
            return Task.CompletedTask;
        }

        DateOnly? target = args.Key switch
        {
            "ArrowLeft" => cursor.AddDays(-1),
            "ArrowRight" => cursor.AddDays(1),
            "ArrowUp" => cursor.AddDays(-7),
            "ArrowDown" => cursor.AddDays(7),
            "PageUp" => cursor.AddMonths(-1),
            "PageDown" => cursor.AddMonths(1),
            "Home" => CalendarDays.StartOfWeek(cursor, FirstDay),
            "End" => CalendarDays.StartOfWeek(cursor, FirstDay).AddDays(6),
            _ => null
        };
        if (target is { } day)
        {
            (cursor, month, focusesCursor) = (day, new(day.Year, day.Month, 1), true);
        }

        return Task.CompletedTask;
    }
}
