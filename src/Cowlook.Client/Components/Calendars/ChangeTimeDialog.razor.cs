using Cowlook.Client.Core.Services.Calendars;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Calendars;

/// <summary>
/// Asks for a time: to move an event or change its length by typing, for everybody who does not drag (specs/ui-05, section 7.5), or to
/// suggest another time to the organiser.
/// </summary>
public sealed partial class ChangeTimeDialog
{
    private DateTime start, end;

    [Inject] private ICalendarService Calendar { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Subject { get; set; } = "";

    /// <summary>In the display zone.</summary>
    [Parameter, EditorRequired] public DateTime Start { get; set; }

    /// <summary>Exclusive.</summary>
    [Parameter, EditorRequired] public DateTime End { get; set; }
    [Parameter] public bool IsAllDay { get; set; }

    /// <summary>The time is only suggested, in a message that is written next.</summary>
    [Parameter] public bool IsProposal { get; set; }

    /// <summary>With the end exclusive again, or null if somebody changed their mind.</summary>
    [Parameter] public EventCallback<(DateTime Start, DateTime End)?> Answered { get; set; }

    private string Title => Text[IsProposal ? "Calendar.Propose.title" : "Calendar.ChangeTime"];

    private bool IsValid => IsAllDay ? end >= start : end > start;

    protected override void OnInitialized() => (start, end) = (Start, IsAllDay ? End.AddDays(-1) : End);

    private void Take((DateTime Start, DateTime End) times) => (start, end) = times;

    private Task ConfirmAsync() => Answered.InvokeAsync((start, IsAllDay ? end.AddDays(1) : end));

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Escape" => Answered.InvokeAsync(null),
        "Enter" when IsValid => ConfirmAsync(),
        _ => Task.CompletedTask
    };
}
