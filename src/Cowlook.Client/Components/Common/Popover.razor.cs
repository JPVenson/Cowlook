using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>
/// A small panel beside the thing it belongs to, or at the bottom of a phone. It takes the focus, and gives it back when it is
/// closed by a key or a button.
/// </summary>
public sealed partial class Popover : IAsyncDisposable
{
    private DotNetObjectReference<Popover>? reference;
    private ScriptModule? module;
    private ElementReference host;

    [Inject] private IJSRuntime Script { get; set; } = default!;

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>A CSS selector for the thing the panel belongs to.</summary>
    [Parameter, EditorRequired] public string Anchor { get; set; } = "";
    [Parameter] public string Class { get; set; } = "";

    /// <summary>Under the thing it belongs to, even if there is room beside it.</summary>
    [Parameter] public bool IsBelow { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }

    /// <summary>Somebody pressed Escape.</summary>
    [Parameter] public EventCallback Closed { get; set; }

    /// <summary>Somebody clicked outside. Without a handler this closes the panel as well.</summary>
    [Parameter] public EventCallback Left { get; set; }

    /// <summary>Keys the panel has no use for itself.</summary>
    [Parameter] public EventCallback<KeyboardEventArgs> KeyPressed { get; set; }

    [JSInvokable]
    public Task LeaveAsync() => Left.HasDelegate ? Left.InvokeAsync() : Closed.InvokeAsync();

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("close", Anchor);
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Common/Popover.razor.js");
            reference = DotNetObjectReference.Create(this);
            await module.RunAsync("open", host, Anchor, reference, IsBelow);
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : KeyPressed.InvokeAsync(args);
}
