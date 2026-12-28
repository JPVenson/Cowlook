namespace Cowlook.Client.Components.Common;

/// <summary>One entry of a <see cref="Menu"/>.</summary>
/// <param name="Command">For tests and shortcuts, see <c>data-cl-command</c>.</param>
/// <param name="IsChecked">Null for an entry that is no choice.</param>
/// <param name="Colour">Shown as a patch in place of the icon.</param>
/// <param name="Depth">How far a folder is indented.</param>
/// <param name="Download">Where the browser gets a file instead of running a command.</param>
public sealed record MenuItem(
    string Command, string Label, Func<Task> Run, string? Icon = null, bool? IsChecked = null, bool IsDisabled = false, bool StartsGroup = false, int Depth = 0,
    string? Colour = null, string? Download = null)
{
    public static MenuItem ForFile(string command, string label, string address, bool startsGroup = false) =>
        new(command, label, () => Task.CompletedTask, "download", StartsGroup: startsGroup, Download: address);
}
