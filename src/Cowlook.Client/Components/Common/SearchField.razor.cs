using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Cowlook.Client.Components.Common;

/// <summary>The search in the head of the application, filled by the page that is shown.</summary>
/// <remarks>
/// It is a component of its own because the head keeps a section only as long as the page hands over the same content. In a page with
/// variables between its elements that is another one every time, and the field would lose the focus with every letter.
/// </remarks>
public sealed partial class SearchField
{
    private ElementReference input;

    [Parameter, EditorRequired] public string Label { get; set; } = "";
    [Parameter] public string Value { get; set; } = "";

    /// <summary>With every letter.</summary>
    [Parameter] public EventCallback<string> ValueChanged { get; set; }

    [Parameter] public bool IsDisabled { get; set; }

    /// <summary>Somebody has pressed Escape.</summary>
    [Parameter] public EventCallback Left { get; set; }

    public ValueTask FocusAsync() => input.FocusAsync();

    private Task HandleKeyAsync(KeyboardEventArgs args) => args.Key == "Escape" ? Left.InvokeAsync() : Task.CompletedTask;
}
