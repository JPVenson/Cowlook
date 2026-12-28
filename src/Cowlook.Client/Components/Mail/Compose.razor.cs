using Cowlook.Client.Services;
using Cowlook.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Mail;

public sealed partial class Compose
{
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Address { get; set; } = string.Empty;
    [Parameter, EditorRequired] public ComposeRequest Request { get; set; } = default!;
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
        if (Request.Original is not { } original)
        {
            return;
        }

        if (Request.Kind != "forward")
        {
            to = original.From?.Address ?? "";
        }

        var prefix = Text[Request.Kind == "forward" ? "ForwardPrefix" : "ReplyPrefix"] + ": ";
        var old = original.Subject ?? "";
        subject = old.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? old : prefix + old;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focus)
        {
            focus = false;
            var target = preview ? toggle : firstRender && Request.Kind is "new" or "forward" ? recipient : editor;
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
