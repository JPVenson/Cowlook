using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>One message in the reading pane. In a conversation it can be closed to a line.</summary>
public sealed partial class MessageCard
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MessageSummary Message { get; set; } = default!;
    [Parameter] public bool IsExpanded { get; set; }
    [Parameter] public bool CanCollapse { get; set; }
    [Parameter] public EventCallback Toggled { get; set; }
    [Parameter] public EventCallback<ComposeRequest> Compose { get; set; }

    private Task ToggleOnClick() => CanCollapse ? Toggled.InvokeAsync() : Task.CompletedTask;
}
