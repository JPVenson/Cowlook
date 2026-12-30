using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>
/// Shows what a stranger wrote. The frame allows no script, and its document forbids everything but its own styles and the
/// pictures cowlook serves (architecture/10, section 3.10).
/// </summary>
public sealed partial class MessageFrame : IAsyncDisposable
{
    [Inject] private ISettingsService Settings { get; set; } = default!;
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter, EditorRequired] public string Html { get; set; } = "";

    /// <summary>Whether the sender chose colours. Then the frame stays light.</summary>
    [Parameter] public bool HasOwnColours { get; set; }

    private ElementReference frame;
    private ScriptModule? module;
    private (string, bool, int)? shown;

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        module ??= new(Script, "./Components/Mail/MessageFrame.razor.js");
        if (shown != (Html, HasOwnColours, Settings.MessageZoom))
        {
            shown = (Html, HasOwnColours, Settings.MessageZoom);
            await module.RunAsync("show", frame, Html, HasOwnColours, Settings.MessageZoom);
        }
    }
}
