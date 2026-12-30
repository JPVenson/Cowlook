using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Mail;

/// <summary>Reads a message aloud while it is shown (specs/ui-02, section 9.12). Only a voice of the device does it, because others send the text to their maker.</summary>
public sealed partial class ReadAloud : IAsyncDisposable
{
    private ScriptModule? module;
    private DotNetObjectReference<ReadAloud>? reference;

    /// <summary><c>starting</c>, <c>reading</c>, <c>paused</c>, or <c>silent</c> if the device has no voice for the language.</summary>
    private string state = "starting";

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;
    [Parameter] public string? Sender { get; set; }
    [Parameter] public string? Subject { get; set; }
    [Parameter, EditorRequired] public string Message { get; set; } = default!;

    /// <summary>Raised when everything was read, or somebody has heard enough.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("stop");
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    [JSInvokable]
    public Task EndAsync() => InvokeAsync(Closed.InvokeAsync);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            (module, reference) = (new(Script, "./Components/Mail/ReadAloud.razor.js"), DotNetObjectReference.Create(this));
            var hasBegun = await module.GetAsync("start", false, SpokenText.From(Sender, Subject, Message), SpokenText.GuessLanguage(Message, Text.Language), reference);
            state = hasBegun ? "reading" : "silent";
            StateHasChanged();
        }
    }

    private async Task PauseAsync()
    {
        await module!.RunAsync(state == "paused" ? "resume" : "pause");
        state = state == "paused" ? "reading" : "paused";
    }
}
