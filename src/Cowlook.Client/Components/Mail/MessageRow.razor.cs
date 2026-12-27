using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

public partial class MessageRow
{
    [Inject] private TimeProvider Clock { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public DemoMessage Message { get; set; } = default!;
    [Parameter] public Guid? ActiveId { get; set; }
    [Parameter] public bool IsSelected { get; set; }
    [Parameter] public EventCallback<Guid> Opened { get; set; }
    [Parameter] public EventCallback<Guid> SelectionChanged { get; set; }

    private int Swatch(string address)
    {
        var color = 0;
        foreach (var character in address)
            color = (color * 3 + char.ToLowerInvariant(character)) % 5;
        return color;
    }

    private Task Open() => Opened.InvokeAsync(Message.Id);

    private Task Toggle(ChangeEventArgs _) => SelectionChanged.InvokeAsync(Message.Id);

    private Task OpenOnKeyDown(KeyboardEventArgs args) =>
        args.Key is "Enter" or " " ? Open() : Task.CompletedTask;
}
