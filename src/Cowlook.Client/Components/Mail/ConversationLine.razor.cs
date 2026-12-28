using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <summary>One message of a conversation that is open in the list, below the row of the conversation.</summary>
public sealed partial class ConversationLine
{
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public MessageSummary Message { get; set; } = default!;

    /// <summary>The name of the folder, if the message is in another one than the list.</summary>
    [Parameter] public string? Place { get; set; }
    [Parameter] public bool IsActive { get; set; }
    [Parameter] public EventCallback Opened { get; set; }
    [Parameter] public EventCallback<MessageAction> Act { get; set; }

    /// <summary>The conversation is to be closed again.</summary>
    [Parameter] public EventCallback Left { get; set; }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key switch
    {
        "Enter" => Opened.InvokeAsync(),
        "ArrowLeft" => Left.InvokeAsync(),
        _ => Task.CompletedTask
    };
}
