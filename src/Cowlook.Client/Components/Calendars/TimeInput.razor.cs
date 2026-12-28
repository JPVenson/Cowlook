using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Calendars;

/// <summary>A time of day to type or to choose in steps of half an hour (specs/ui-05, section 8.3).</summary>
public sealed partial class TimeInput : IAsyncDisposable
{
    private const int Step = 30;
    private const int StepsOfDay = 48;

    private readonly string listId = $"cl-times-{Guid.NewGuid():N}";
    private string? typed;
    private bool isOpen, isWrong;

    // Blazor asks whether a key goes on to the form after the key has been handled. By then the list that took it may be closed.
    private bool keepsKey;
    private int highlighted;
    private ElementReference host;
    private ScriptModule? module;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DateTime Value { get; set; }

    /// <summary>The start, where this is the end. The list begins after it and says how long that is.</summary>
    [Parameter] public DateTime? From { get; set; }
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter] public string? Field { get; set; }
    [Parameter] public EventCallback<DateTime> Changed { get; set; }

    private IReadOnlyList<DateTime> Times => From is { } start
        ? [.. Enumerable.Range(1, StepsOfDay - 1).Select(step => start.AddMinutes(step * Step))]
        : [.. Enumerable.Range(0, StepsOfDay).Select(step => Value.Date.AddMinutes(step * Step))];

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Calendars/TimeInput.razor.js");
            await module.RunAsync("watch", host);
        }

        if (isOpen)
        {
            await module!.RunAsync("reveal", host);
        }
    }

    private void Open()
    {
        if (!isOpen)
        {
            var times = Times;
            highlighted = Math.Clamp(times.Count(time => time < Value), 0, times.Count - 1);
            isOpen = true;
        }
    }

    private async Task HandleKeyAsync(KeyboardEventArgs args)
    {
        keepsKey = isOpen;
        switch (args.Key)
        {
            case "ArrowDown" or "ArrowUp" when !isOpen:
                Open();
                break;
            case "ArrowDown" or "ArrowUp":
                highlighted = Math.Clamp(highlighted + (args.Key == "ArrowDown" ? 1 : -1), 0, StepsOfDay - (From is null ? 1 : 2));
                typed = null;
                break;
            case "Enter" when isOpen && typed is null:
                await TakeAsync(Times[highlighted]);
                break;
            case "Enter":
                await CommitAsync();
                break;
            case "Escape":
                (isOpen, typed, isWrong) = (false, null, false);
                break;
        }
    }

    private Task TakeAsync(DateTime time)
    {
        (isOpen, typed, isWrong) = (false, null, false);
        return time == Value ? Task.CompletedTask : Changed.InvokeAsync(time);
    }

    private Task CommitAsync()
    {
        isOpen = false;
        if (typed is null)
        {
            return Task.CompletedTask;
        }

        if (!TypedTime.TryRead(typed, Text.Culture.DateTimeFormat.ShortTimePattern.Contains('t', StringComparison.Ordinal), TimeOnly.FromDateTime(Value), out var time))
        {
            // What was typed goes and the time from before stays, but somebody has to notice.
            (typed, isWrong) = (null, true);
            return Task.CompletedTask;
        }

        return TakeAsync(Value.Date + time.ToTimeSpan());
    }

    private Task LeaveAsync() => CommitAsync();
}
