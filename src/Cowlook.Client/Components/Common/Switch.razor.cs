using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

public sealed partial class Switch
{
    [Parameter, EditorRequired] public bool IsOn { get; set; }

    [Parameter] public string? Label { get; set; }

    /// <summary>For a switch without a label of its own.</summary>
    [Parameter] public string? AccessibleName { get; set; }

    [Parameter] public string? Command { get; set; }

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public EventCallback<bool> Changed { get; set; }

    private Task ToggleAsync(ChangeEventArgs args) => Changed.InvokeAsync(args.Value is true);
}
