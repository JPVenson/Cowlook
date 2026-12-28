using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>Commands at the pointer. Everything in it exists elsewhere as well, so nobody needs it.</summary>
public sealed partial class ContextMenu
{
    private ElementReference list;

    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<MenuItem> Items { get; set; } = [];

    /// <summary>Where the pointer is, in the window.</summary>
    [Parameter] public double Left { get; set; }
    [Parameter] public double Top { get; set; }
    [Parameter] public EventCallback Closed { get; set; }

    private string X => Left.ToString("0", CultureInfo.InvariantCulture);

    private string Y => Top.ToString("0", CultureInfo.InvariantCulture);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await list.FocusAsync();
        }
    }

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Closed.InvokeAsync() : Task.CompletedTask;

    private async Task RunAsync(MenuItem item)
    {
        // Closed first, because the command may open another menu in its place.
        await Closed.InvokeAsync();
        await item.Run();
    }
}
