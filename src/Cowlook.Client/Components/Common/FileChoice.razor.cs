using Cowlook.Client.Core.Services;
using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>The field of a dialog for the files to import. It begins with those that were dropped on the page (<see cref="FileDrop"/>).</summary>
public sealed partial class FileChoice : IAsyncDisposable
{
    private InputFile? input;
    private ScriptModule? module;

    [Inject] private IJSRuntime Script { get; set; } = default!;
    [CascadingParameter] private MailText Text { get; set; } = default!;

    [Parameter, EditorRequired] public string Label { get; set; } = "";

    /// <summary>What the browser offers at first, as in HTML. Somebody can choose something else, and the server looks at the content.</summary>
    [Parameter, EditorRequired] public string Accept { get; set; } = "";
    [Parameter] public bool Disabled { get; set; }
    [Parameter] public EventCallback<IReadOnlyList<LocalFile>> Chosen { get; set; }

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            module = new(Script, FileDrop.ScriptPath);
            await module.RunAsync("take", input!.Element);
        }
    }

    private Task TakeAsync(InputFileChangeEventArgs args) => Chosen.InvokeAsync(args.FileCount == 0 ? [] : [.. args.GetMultipleFiles(args.FileCount).Select(file => file.ToLocal())]);
}
