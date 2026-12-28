namespace Cowlook.Core.Rendering;

/// <summary>Counts for the log and for tests. They reveal nothing about the content.</summary>
public sealed record RenderStats(
    int Elements, int RemovedElements, int RemovedAttributes, int RemovedStyles, int Links)
{
    public static RenderStats None { get; } = new(0, 0, 0, 0, 0);
}
