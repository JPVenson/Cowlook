namespace Cowlook.Client.Components.Common;

/// <param name="Name">The command of the browser's editing function.</param>
/// <param name="Label">Resource key.</param>
internal sealed record EditorTool(string Name, string Label, string Icon, bool IsToggle = false, bool StartsGroup = false, string? Value = null);
