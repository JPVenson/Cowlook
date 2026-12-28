using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>Commands at the pointer. Everything in it exists elsewhere as well, so nobody needs it.</summary>
public sealed partial class ContextMenu : IAsyncDisposable
{
    private ElementReference list;
    private ScriptModule? module;

    [Inject] private IJSRuntime Script { get; set; } = default!;

    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<MenuItem> Items { get; set; } = [];

    /// <summary>Where the pointer is, in the window.</summary>
    [Parameter] public double Left { get; set; }
    [Parameter] public double Top { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, "./Components/Common/Menu.razor.js");
            await module.RunAsync("openAtPoint", list, Left, Top);
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? CloseAsync() : Task.CompletedTask;

    private async Task CloseAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("close", list);
        }

        await Closed.InvokeAsync();
    }

    private async Task RunAsync(MenuItem item)
    {
        // Closed first, because the command may open another menu in its place.
        await CloseAsync();
        await item.Run();
    }
}
