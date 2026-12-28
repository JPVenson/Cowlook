using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>Asks for a day and a time in the future.</summary>
public sealed partial class TimeDialog
{
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter, EditorRequired] public string ConfirmLabel { get; set; } = "";
    [Parameter] public EventCallback<DateTimeOffset> Confirmed { get; set; }
    [Parameter] public EventCallback Cancelled { get; set; }

    private DateTime value;
    private ElementReference input;

    private DateTime Earliest => Clock.GetLocalNow().DateTime;

    protected override void OnInitialized() => value = Earliest.Date.AddDays(1).AddHours(8);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await input.FocusAsync();
        }
    }

    private Task ConfirmAsync() => Confirmed.InvokeAsync(new DateTimeOffset(value, TimeZoneInfo.Local.GetUtcOffset(value)));
}
