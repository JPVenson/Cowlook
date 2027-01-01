using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Settings;

/// <summary>Which commands stand on a row, in the command bar and below a message, and what a finger on a row does (specs/ui-04, section 12.9).</summary>
public sealed partial class ActionSettingsPage : IDisposable
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    private IReadOnlyList<(string Place, IReadOnlyList<string> Choices, IReadOnlyList<string> Chosen)> Places =>
    [
        ("row", ActionSettings.RowChoices, Settings.Actions.Row),
        ("bar", ActionSettings.BarChoices, Settings.Actions.Bar),
        ("message", ActionSettings.MessageChoices, Settings.Actions.Message)
    ];

    private IReadOnlyList<(string Side, string Chosen)> Sides => [("swipeLeft", Settings.Actions.SwipeLeft), ("swipeRight", Settings.Actions.SwipeRight)];

    private bool IsDefault => ActionSettings.Default is var usual && (Settings.Actions.SwipeLeft, Settings.Actions.SwipeRight) == (usual.SwipeLeft, usual.SwipeRight) && Settings.Actions.Row.SequenceEqual(usual.Row) && Settings.Actions.Bar.SequenceEqual(usual.Bar) && Settings.Actions.Message.SequenceEqual(usual.Message);

    public void Dispose() => Settings.Changed -= Refresh;

    protected override void OnInitialized() => Settings.Changed += Refresh;

    private static string LabelOf(string name) => name switch
    {
        "read" or "unread" => "Actions.read",
        "flag" => "Flag",
        "pin" => "Pin",
        "move" => "MoveTo",
        "archive" => "Archive",
        "junk" => "MarkJunk",
        "categorize" => "Categorize",
        "quickSteps" => "QuickSteps",
        "snooze" => "Snooze",
        "sweep" => "Sweep",
        "forwardAttached" => "ForwardAttached",
        "task" => "Todo.FromMail",
        "event" => "Calendar.FromMail",
        "window" => "OpenInWindow",
        "print" => "Print",
        "none" => "Actions.none",
        _ => "Delete"
    };

    private static string IconOf(string name) => name switch
    {
        "read" or "unread" => "mail",
        "categorize" => "tag",
        "quickSteps" => "steps",
        "snooze" => "clock",
        "forwardAttached" => "forward",
        "task" => "tasks",
        "event" => "calendar",
        _ => name
    };

    private Task ToggleAsync(string place, string name)
    {
        var (_, choices, chosen) = Places.First(entry => entry.Place == place);
        IReadOnlyList<string> changed = [.. choices.Where(choice => choice == name ? !chosen.Contains(choice) : chosen.Contains(choice))];
        return Settings.SetActionsAsync(place switch { "row" => new(Row: changed), "bar" => new(Bar: changed), _ => new(Message: changed) });
    }

    private Task SetSwipeAsync(string side, string? name) => Settings.SetActionsAsync(side == "swipeLeft" ? new(SwipeLeft: name) : new(SwipeRight: name));

    private Task ResetAsync() => Settings.SetActionsAsync(new(ActionSettings.Default.Row, ActionSettings.Default.Bar, ActionSettings.Default.Message, ActionSettings.Default.SwipeLeft, ActionSettings.Default.SwipeRight));

    private void Refresh() => _ = InvokeAsync(StateHasChanged);
}
