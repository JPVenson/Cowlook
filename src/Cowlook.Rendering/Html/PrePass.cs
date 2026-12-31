using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>What happens before the sanitiser (10-security, 3.3, P4): note the base address and delete whole subtrees.</summary>
internal sealed class PrePass(IHtmlDocument document, PipelineRequest request, RenderCounter counter)
{
    public Uri? BaseUri { get; private set; }

    public void Run()
    {
        BaseUri = document.QuerySelectorAll("base[href]").Select(element => UrlPolicy.ReadBase(element.GetAttribute("href")))
            .FirstOrDefault(uri => uri is not null);

        CleanAttributes(document.DocumentElement);
        var removed = new List<INode>();
        foreach (var (node, _) in Dom.Walk(document.DocumentElement))
        {
            if (node is IElement element)
            {
                if (IsDeleted(element))
                {
                    removed.Add(element);
                    counter.Note($"<{element.LocalName}>");
                    continue;
                }

                CleanAttributes(element);
            }
            else if (node is IText text)
            {
                CleanText(text);
            }
        }

        counter.RemovedElements += removed.Count;
        counter.WasReduced |= removed.Count > 0;
        Dom.Remove(removed);
    }

    private bool IsDeleted(IElement element) =>
        element.NamespaceUri != NamespaceNames.HtmlUri
        || RenderPolicy.DeletedWithContent.Contains(element.LocalName)
        || (element.LocalName == "style" && !IsStyleKept(element));

    /// <summary>
    /// A style for another medium or in another language would come to life without its attributes. Styles beyond the budget
    /// are deleted as a whole, because half of one could mean something else.
    /// </summary>
    private bool IsStyleKept(IElement element)
    {
        var length = element.TextContent.Length;
        if (!request.KeepsStyleElements
            || element.GetAttribute("type") is { } type && !type.Trim().Equals("text/css", StringComparison.OrdinalIgnoreCase) && type.Trim().Length > 0
            || element.GetAttribute("media") is { } media && media.Trim().ToUpperInvariant() is not ("" or "ALL" or "SCREEN")
            || length > RenderPolicy.MaxStyleLength || counter.StyleElements >= RenderPolicy.MaxStyleElements
            || counter.StyleChars + length > RenderPolicy.MaxTotalStyleLength)
        {
            return false;
        }

        counter.StyleElements++;
        counter.StyleChars += length;
        return true;
    }

    private void CleanAttributes(IElement element)
    {
        // The parser accepts names that cannot be written back. The sanitiser removes those and all others that are not listed.
        foreach (var attribute in element.Attributes.Where(attribute => RenderPolicy.Attributes.Contains(attribute.Name)).ToArray())
        {
            if (attribute.Value.Length > RenderPolicy.MaxAttributeLength)
            {
                element.RemoveAttribute(attribute.Name);
                counter.RemovedAttributes++;
                counter.WasReduced = true;
            }
            else if (attribute.Value.Any(IsUnwanted))
            {
                element.SetAttribute(attribute.Name, Clean(attribute.Value));
            }
        }

        if (element.GetAttribute("style") is not { } style)
        {
            return;
        }

        if (request.IsOutgoing && style.Contains("var(", StringComparison.OrdinalIgnoreCase))
        {
            element.SetAttribute("style", style = CssPreparation.FlattenVariables(style));
        }

        if (style.Contains("url(", StringComparison.OrdinalIgnoreCase))
        {
            element.SetAttribute("style", CssPreparation.EncodeAddresses(style));
        }
    }

    private static void CleanText(IText text)
    {
        if (text.Data.Any(IsUnwanted))
        {
            text.Data = Clean(text.Data);
        }
    }

    // A carriage return, which only a character reference can bring here, reads as a line feed the next time.
    private static bool IsUnwanted(char c) => c < ' ' && c is not ('\t' or '\n');

    private static string Clean(string value) =>
        new([.. value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Where(c => !IsUnwanted(c))]);
}
