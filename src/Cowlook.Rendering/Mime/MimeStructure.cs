namespace Cowlook.Rendering.Mime;

/// <param name="Root">Null if the message has no body at all.</param>
/// <param name="IsTruncated">The message has too many parts or could not be read to its end.</param>
internal sealed record MimeStructure(MimeNode? Root, bool IsTruncated)
{
    /// <summary>All entities in reading order, embedded messages and their parts included.</summary>
    public IEnumerable<MimeNode> All()
    {
        var pending = new Stack<MimeNode>();
        if (Root is not null)
        {
            pending.Push(Root);
        }

        while (pending.TryPop(out var node))
        {
            yield return node;
            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                pending.Push(node.Children[i]);
            }
        }
    }
}
