using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Mail;

/// <summary>The commands on a row of the list, while the pointer or the focus is on it. The person chooses which.</summary>
public sealed partial class RowActions
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    /// <summary><c>row</c> or <c>child</c>, for the names of the commands.</summary>
    [Parameter, EditorRequired] public string Kind { get; set; } = "";
    [Parameter] public bool IsUnread { get; set; }
    [Parameter] public bool IsFlagged { get; set; }
    [Parameter] public bool IsPinned { get; set; }
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    /// <summary>Asks for a folder. Where nobody listens, there is no such button.</summary>
    [Parameter] public EventCallback MoveWanted { get; set; }
}
