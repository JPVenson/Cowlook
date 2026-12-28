using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>
/// Makes the whole page a place for files. Something in it with <c>data-cl-files-into</c> and an id takes them for itself. The files wait in
/// the browser until a <see cref="FileChoice"/> appears, so the page has to open one.
/// </summary>
public sealed partial class FileDrop : IAsyncDisposable
{
    public const string ScriptPath = "./Components/Common/FileDrop.razor.js";

    private DotNetObjectReference<FileDrop>? reference;
    private ScriptModule? module;
    private ElementReference zone;

    [Inject] private IJSRuntime Script { get; set; } = default!;

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>With the id of what they were dropped on, or null for the page.</summary>
    [Parameter] public EventCallback<Guid?> Dropped { get; set; }

    public async ValueTask DisposeAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("leave", zone);
            await module.DisposeAsync();
        }

        reference?.Dispose();
    }

    [JSInvokable]
    public Task DropAsync(string? into) => Dropped.InvokeAsync(Guid.TryParse(into, out var id) ? id : null);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, ScriptPath);
            reference = DotNetObjectReference.Create(this);
            await module.RunAsync("enter", zone, reference);
        }
    }
}
