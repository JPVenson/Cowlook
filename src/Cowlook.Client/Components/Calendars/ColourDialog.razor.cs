using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Any colour for a calendar. What an event looks like in it is shown at once, because light and dark theme derive their own tones.</summary>
public sealed partial class ColourDialog
{
    private string colour = "";
    private ElementReference input;

    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarSummary Calendar { get; set; } = default!;
    [Parameter] public EventCallback<string> Chosen { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    protected override void OnInitialized() => colour = Calendar.Color.ToLowerInvariant();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await input.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;
}
