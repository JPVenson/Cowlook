using Microsoft.AspNetCore.Components;

namespace Cowlook.Client.Components.Common;

/// <summary>Shows something above everything else, for as long as it is there.</summary>
/// <remarks>
/// The section makes its content anew whenever it gets another delegate, and what a person was typing is gone. In a page whose markup
/// has variables that happens with every rendering. Here the delegate belongs to this component and stays the same.
/// </remarks>
public sealed partial class Overlay
{
    [Parameter, EditorRequired] public RenderFragment ChildContent { get; set; } = default!;

    /// <summary>Above the settings, which are an overlay themselves.</summary>
    [Parameter] public bool IsRaised { get; set; }
}
