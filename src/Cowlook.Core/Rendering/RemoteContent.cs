namespace Cowlook.Core.Rendering;

/// <param name="IsBlocked">Whether at least one reference has no address in the HTML.</param>
/// <param name="Hosts">The distinct hosts of the references, as A-labels, in order of appearance.</param>
/// <param name="TrackersRemoved">Images that are never loaded, because they are invisible (10-security, 4.4).</param>
/// <param name="Dropped">References beyond the limit per message. They cannot be loaded.</param>
public sealed record RemoteContent(
    bool IsBlocked,
    IReadOnlyList<RemoteReference> References,
    IReadOnlyList<string> Hosts,
    int TrackersRemoved,
    int Dropped)
{
    public static RemoteContent None { get; } = new(false, [], [], 0, 0);
}
