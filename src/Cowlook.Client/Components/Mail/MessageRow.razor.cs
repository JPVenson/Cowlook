using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

/// <remarks>
/// The order of the lines is markup, so that a screen reader hears what the eye sees. Leading element and preview
/// lines are styles of the list around the rows.
/// </remarks>
public sealed partial class MessageRow
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DemoMessage Message { get; set; } = default!;
    [Parameter] public Guid? ActiveId { get; set; }
    [Parameter] public bool IsSelected { get; set; }
    [Parameter] public EventCallback<Guid> Opened { get; set; }
    [Parameter] public EventCallback<Guid> SelectionChanged { get; set; }

    private (string Class, string Text)[] Lines => Settings.SenderFirst
        ? [("cl-sender", Message.Sender), ("cl-subject", Message.Subject)]
        : [("cl-subject", Message.Subject), ("cl-sender", Message.Sender)];

    private Task Open() => Opened.InvokeAsync(Message.Id);

    private Task Toggle() => SelectionChanged.InvokeAsync(Message.Id);

    private Task OpenOnClick(MouseEventArgs args) => args.CtrlKey || args.MetaKey ? Toggle() : Open();

    private Task OpenOnKeyDown(KeyboardEventArgs args) =>
        args.Key is "Enter" or " " ? Open() : Task.CompletedTask;
}
