using System.Text;
using AngleSharp;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Ganss.Xss;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Parsing, writing and comparing trees. No method here recurses, because the depth of a tree is chosen by a sender.
/// </summary>
internal static class Dom
{
    /// <summary>
    /// The frame has no script, so a browser reads the content of noscript as markup. The parser has to do the same.
    /// </summary>
    private static readonly HtmlParserOptions ParserOptions = new() { IsScripting = false };

    private static readonly IConfiguration WithStyles = Configuration.Default.WithCss(new CssParserOptions
    {
        IsIncludingUnknownDeclarations = true,
        IsIncludingUnknownRules = true,
        IsToleratingInvalidSelectors = true
    });

    /// <summary>
    /// Every document is read in standards mode, whatever its own document type says. The output has that mode as well, and a
    /// table inside a paragraph, for example, yields different trees in the two modes.
    /// </summary>
    private const string DocumentType = "<!DOCTYPE html>";

    /// <summary>The parser the sanitiser works with. It keeps an object model of all styles.</summary>
    public static HtmlParser CreateStyleParser() => new(ParserOptions, BrowsingContext.New(WithStyles));

    public static IHtmlDocument ParseWithStyles(string html) => CreateStyleParser().ParseDocument(DocumentType + html);

    /// <summary>Reads without looking into styles.</summary>
    public static IHtmlDocument Parse(string html) =>
        new HtmlParser(ParserOptions, BrowsingContext.New(Configuration.Default)).ParseDocument(DocumentType + html);

    /// <summary>Writes the root element and everything in it.</summary>
    public static string Write(IHtmlDocument document) => document.DocumentElement.ToHtml(HtmlFormatter.Instance);

    public static string WriteDocument(IHtmlDocument document) => DocumentType + Write(document);

    public static string WriteContent(IElement element) => element.ChildNodes.ToHtml(HtmlFormatter.Instance);

    /// <summary>All nodes below the root in document order, with their depth. The root itself has depth 0.</summary>
    public static IEnumerable<(INode Node, int Depth)> Walk(INode root)
    {
        var pending = new Stack<(INode Node, int Depth)>();
        pending.Push((root, 0));
        while (pending.TryPop(out var current))
        {
            if (current.Depth > 0)
            {
                yield return current;
            }

            var children = current.Node.ChildNodes;
            for (var i = children.Length - 1; i >= 0; i--)
            {
                pending.Push((children[i], current.Depth + 1));
            }
        }
    }

    public static List<IElement> Elements(INode root) => [.. Walk(root).Select(item => item.Node).OfType<IElement>()];

    /// <summary>Whether two trees have the same elements, attributes and text. Text that is split differently is equal.</summary>
    public static bool IsSame(INode left, INode right)
    {
        using var a = Describe(left).GetEnumerator();
        using var b = Describe(right).GetEnumerator();
        while (true)
        {
            var (hasLeft, hasRight) = (a.MoveNext(), b.MoveNext());
            if (hasLeft != hasRight || (hasLeft && !IsSame(a.Current, b.Current)))
            {
                return false;
            }

            if (!hasLeft)
            {
                return true;
            }
        }
    }

    private static bool IsSame((int Depth, INode? Node, string Text) left, (int Depth, INode? Node, string Text) right)
    {
        if (left.Depth != right.Depth || left.Text != right.Text || left.Node is null != right.Node is null)
        {
            return false;
        }

        if (left.Node is not IElement a || right.Node is not IElement b)
        {
            return left.Node?.NodeType == right.Node?.NodeType;
        }

        return a.LocalName == b.LocalName && a.NamespaceUri == b.NamespaceUri && a.Attributes.Length == b.Attributes.Length
            && a.Attributes.All(attribute => b.GetAttribute(attribute.Name) == attribute.Value);
    }

    private static IEnumerable<(int Depth, INode? Node, string Text)> Describe(INode root)
    {
        var text = new StringBuilder();
        var textDepth = 0;
        foreach (var (node, depth) in Walk(root))
        {
            if (node is IText part)
            {
                if (text.Length > 0 && textDepth != depth)
                {
                    yield return (textDepth, null, text.ToString());
                    text.Clear();
                }

                textDepth = depth;
                text.Append(part.Data);
                continue;
            }

            if (text.Length > 0)
            {
                yield return (textDepth, null, text.ToString());
                text.Clear();
            }

            yield return (depth, node, "");
        }

        if (text.Length > 0)
        {
            yield return (textDepth, null, text.ToString());
        }
    }

    /// <summary>
    /// Replaces nodes, or removes them where the replacement is null. The time is linear in the number of children, where one
    /// by one it would be quadratic.
    /// </summary>
    public static void Replace(IReadOnlyDictionary<INode, INode?> replacements)
    {
        foreach (var parent in replacements.Keys.Select(node => node.Parent).OfType<INode>().Distinct().ToArray())
        {
            var children = parent.ChildNodes.ToArray();
            for (var i = children.Length - 1; i >= 0; i--)
            {
                parent.RemoveChild(children[i]);
            }

            foreach (var child in children)
            {
                if (!replacements.TryGetValue(child, out var replacement))
                {
                    parent.AppendChild(child);
                }
                else if (replacement is not null)
                {
                    parent.AppendChild(replacement);
                }
            }
        }
    }

    public static void Remove(IEnumerable<INode> nodes) => Replace(nodes.ToDictionary(node => node, _ => (INode?)null));

    public static void MoveChildren(INode source, INode target)
    {
        var children = source.ChildNodes.ToArray();
        for (var i = children.Length - 1; i >= 0; i--)
        {
            source.RemoveChild(children[i]);
        }

        foreach (var child in children)
        {
            target.AppendChild(child);
        }
    }
}
