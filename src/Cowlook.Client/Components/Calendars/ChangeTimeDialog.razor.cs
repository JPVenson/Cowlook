using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>Moves an event or changes its length by typing, for everybody who does not drag (specs/ui-05, section 7.5).</summary>
public sealed partial class ChangeTimeDialog
{
    private DateTime start, end;

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public CalendarItem Item { get; set; } = default!;
    [Parameter] public EventCallback<EventMove?> Answered { get; set; }

    private bool IsValid => Item.Event.IsAllDay ? end >= start : end > start;

    protected override void OnInitialized() => (start, end) = (Item.Start, Item.Event.IsAllDay ? Item.End.AddDays(-1) : Item.End);

    private void Take((DateTime Start, DateTime End) times) => (start, end) = times;

    private Task ConfirmAsync() => Answered.InvokeAsync(new(Item, start, Item.Event.IsAllDay ? end.AddDays(1) : end));

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Escape" => Answered.InvokeAsync(null),
        "Enter" when IsValid => ConfirmAsync(),
        _ => Task.CompletedTask
    };
}
