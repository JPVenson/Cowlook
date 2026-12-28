using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Todo;

/// <summary>Asks for a day. One in the past is allowed, because a task can be late when it is written down.</summary>
public sealed partial class TaskDayDialog
{
    private DateOnly? value;
    private ElementReference input;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public DateOnly Value { get; set; }
    [Parameter] public EventCallback<DateOnly> Confirmed { get; set; }
    [Parameter] public EventCallback Cancelled { get; set; }

    protected override void OnInitialized() => value = Value;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await input.FocusAsync();
        }
    }

    private Task ConfirmAsync() => value is { } day ? Confirmed.InvokeAsync(day) : Task.CompletedTask;

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Cancelled.InvokeAsync() : Task.CompletedTask;
}
