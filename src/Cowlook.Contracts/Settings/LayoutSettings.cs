namespace Cowlook.Contracts;

/// <summary>Sizes of the panes in pixels. 0 leaves them to cowlook.</summary>
public sealed record LayoutSettings(int FolderWidth, int ListWidth, int ListHeight);
