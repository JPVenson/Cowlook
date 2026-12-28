using System.Globalization;
using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Start and end of an event. A new start takes the end along (specs/ui-05, section 8.3).</summary>
public sealed partial class TimeFields
{
    private ElementReference first;

    // What somebody has typed and what is in the field instead.
    private IReadOnlyList<(DateTime Typed, DateTime Instead)> skipped = [];

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public bool IsAllDay { get; set; }
    [Parameter, EditorRequired] public DateTime Start { get; set; }

    /// <summary>For whole days the last of them.</summary>
    [Parameter, EditorRequired] public DateTime End { get; set; }
    [Parameter] public EventCallback<(DateTime Start, DateTime End)> Changed { get; set; }
    [Parameter] public bool IsFocused { get; set; }

    /// <summary>In which the times are meant.</summary>
    [Parameter] public string? Zone { get; set; }

    /// <summary>Only in the two nights of the year in which somebody has to know.</summary>
    private IEnumerable<string> Notes => IsAllDay || Zone is null ? [] :
        [.. skipped.Concat(FindSkipped(Zone, Start, End)).Distinct().Select(time => Text.Say("TimeSkipped", Text.Time(time.Typed), Text.Time(time.Instead))),
            .. new[] { Start, End }.Distinct().Where(time => ClockChanges.IsTwice(time, Zone)).Select(time => Text.Say("TimeTwice", Text.Time(time)))];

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

    private Task TakeAsync(DateTime value, bool isStart)
    {
        var times = isStart ? (Start: value, End: End + (value - Start)) : (Start, End: value);
        skipped = [];
        if (!IsAllDay && Zone is not null)
        {
            skipped = [.. FindSkipped(Zone, value)];
            times = ClockChanges.Settle(times.Start, times.End, Zone);
        }

        return Changed.InvokeAsync(times);
    }

    private static IEnumerable<(DateTime Typed, DateTime Instead)> FindSkipped(string zone, params IEnumerable<DateTime> times) =>
        times.Select(time => (Typed: time, Instead: ClockChanges.FindInstead(time, zone))).Where(time => time.Instead is not null).Select(time => (time.Typed, time.Instead!.Value));
}
