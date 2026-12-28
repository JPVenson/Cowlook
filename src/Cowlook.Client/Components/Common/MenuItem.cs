namespace Cowlook.Client.Components.Common;

/// <summary>One entry of a <see cref="Menu"/>.</summary>
/// <param name="Command">For tests and shortcuts, see <c>data-cl-command</c>.</param>
/// <param name="IsChecked">Null for an entry that is no choice.</param>
/// <param name="Colour">Shown as a patch in place of the icon.</param>
/// <param name="Depth">How far a folder is indented.</param>
public sealed record MenuItem(
    string Command, string Label, Func<Task> Run, string? Icon = null, bool? IsChecked = null, bool IsDisabled = false, bool StartsGroup = false, int Depth = 0,
    string? Colour = null);
