using Cowlook.Client.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Cowlook.Client.Components.Common;

/// <summary>A button with a list of commands or choices behind it.</summary>
public sealed partial class Menu : IAsyncDisposable
{
    [Inject] private IJSRuntime Script { get; set; } = default!;
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<MenuItem> Items { get; set; } = [];
    [Parameter] public string? Icon { get; set; }
    [Parameter] public string? Command { get; set; }
    [Parameter] public string ButtonClass { get; set; } = "cl-icon-button";
    [Parameter] public bool ShowsLabel { get; set; }

    /// <summary>For a button at the end of something. Without enough room the menu opens to the other side anyway.</summary>
    [Parameter] public bool OpensUpwards { get; set; }
    [Parameter] public bool Disabled { get; set; }

    /// <summary>Another menu has led here, so nobody has to press the button as well.</summary>
    [Parameter] public bool IsOpenAtFirst { get; set; }

    private bool IsOpen { get; set; }
    private ElementReference button, list;
    private ScriptModule? module;
    private bool isNew;

    private static string? Checked(MenuItem item) => item.IsChecked is { } isChecked ? (isChecked ? "true" : "false") : null;

    public ValueTask DisposeAsync() => module?.DisposeAsync() ?? ValueTask.CompletedTask;

    protected override void OnInitialized() => (IsOpen, isNew) = (IsOpenAtFirst, IsOpenAtFirst);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (isNew)
        {
            isNew = false;
            module ??= new(Script, "./Components/Common/Menu.razor.js");
            await module.RunAsync("openAtButton", list, button, OpensUpwards);
        }
    }

    private Task ToggleAsync()
    {
        if (IsOpen)
        {
            return CloseAsync();
        }

        (IsOpen, isNew) = (true, true);
        return Task.CompletedTask;
    }

    private async Task CloseAsync()
    {
        if (module is not null)
        {
            await module.RunAsync("close", list);
        }

        IsOpen = false;
    }

    private async Task CloseOnEscape(KeyboardEventArgs args)
    {
        if (IsOpen && args.Key == "Escape")
        {
            await CloseAsync();
        }
    }

    private async Task RunAsync(MenuItem item)
    {
        await CloseAsync();
        await (item.Download is { } address ? module!.RunAsync("download", address) : item.Run());
    }
}
