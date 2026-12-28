using System.Globalization;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Start and end of an event. A new start takes the end along (specs/ui-05, section 8.3).</summary>
public sealed partial class TimeFields
{
    private ElementReference first;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public bool IsAllDay { get; set; }
    [Parameter, EditorRequired] public DateTime Start { get; set; }

    /// <summary>For whole days the last of them.</summary>
    [Parameter, EditorRequired] public DateTime End { get; set; }
    [Parameter] public EventCallback<(DateTime Start, DateTime End)> Changed { get; set; }
    [Parameter] public bool IsFocused { get; set; }

    private bool IsValid => IsAllDay ? End.Date >= Start.Date : End > Start;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && IsFocused)
        {
            await first.FocusAsync();
        }
    }

    private Task TakeDateAsync(ChangeEventArgs args, bool isStart) =>
        DateOnly.TryParseExact(args.Value as string, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && date.Year >= 1900
            ? TakeAsync(date.ToDateTime(TimeOnly.FromDateTime(isStart ? Start : End)), isStart) : Task.CompletedTask;

    private Task TakeTimeAsync(ChangeEventArgs args, bool isStart) =>
        TimeOnly.TryParse(args.Value as string, CultureInfo.InvariantCulture, out var time)
            ? TakeAsync((isStart ? Start : End).Date + time.ToTimeSpan(), isStart) : Task.CompletedTask;

    private Task TakeAsync(DateTime value, bool isStart) => Changed.InvokeAsync(isStart ? (value, End + (value - Start)) : (Start, value));
}
