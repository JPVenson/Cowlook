using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>A button with a list of commands or choices behind it.</summary>
public sealed partial class Menu
{
    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter, EditorRequired] public IReadOnlyList<MenuItem> Items { get; set; } = [];
    [Parameter] public string? Icon { get; set; }
    [Parameter] public string? Command { get; set; }
    [Parameter] public string ButtonClass { get; set; } = "cl-icon-button";
    [Parameter] public bool ShowsLabel { get; set; }
    [Parameter] public bool OpensUpwards { get; set; }
    [Parameter] public bool Disabled { get; set; }

    private bool IsOpen { get; set; }
    private ElementReference button;

    private static string? Checked(MenuItem item) => item.IsChecked is { } isChecked ? (isChecked ? "true" : "false") : null;

    private void Toggle() => IsOpen = !IsOpen;

    private void Close() => IsOpen = false;

    private async Task CloseOnEscape(KeyboardEventArgs args)
    {
        if (IsOpen && args.Key == "Escape")
        {
            Close();
            await button.FocusAsync();
        }
    }

    private Task RunAsync(MenuItem item)
    {
        Close();
        return item.Run();
    }
}
