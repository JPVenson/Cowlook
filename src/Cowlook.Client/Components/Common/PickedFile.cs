namespace Cowlook.Client.Components.Common;

/// <summary>A file somebody chose, dropped or pasted. Its content stays in the browser until it is uploaded.</summary>
/// <param name="IsInline">A picture for the text.</param>
public sealed record PickedFile(int Key, string Name, long Size, bool IsInline);
