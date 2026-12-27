using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

public sealed partial class Compose
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Address { get; set; } = string.Empty;
    [Parameter] public DemoMessage? Original { get; set; }
    [Parameter, EditorRequired] public string Mode { get; set; } = "New";
    [Parameter] public EventCallback Close { get; set; }

    private string from = string.Empty;
    private string to = string.Empty;
    private string subject = string.Empty;
    private string body = string.Empty;
    private bool preview;
    private bool focus = true;
    private ElementReference recipient;
    private ElementReference editor;
    private ElementReference toggle;

    protected override void OnInitialized()
    {
        from = Address;
        if (Original is null)
            return;

        if (Mode == "Reply")
            to = Original.Address;

        var prefix = Text[Mode == "Reply" ? "ReplyPrefix" : "ForwardPrefix"] + ": ";
        subject = Original.Subject.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? Original.Subject
            : prefix + Original.Subject;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focus)
        {
            focus = false;
            var target = preview ? toggle : firstRender && Mode != "Reply" ? recipient : editor;
            await target.FocusAsync();
        }
    }

    private void TogglePreview()
    {
        preview = !preview;
        focus = true;
    }

    private Task CloseOnEscape(KeyboardEventArgs args) =>
        args.Key == "Escape" ? Close.InvokeAsync() : Task.CompletedTask;
}
