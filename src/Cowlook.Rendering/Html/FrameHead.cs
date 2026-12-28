using AngleSharp.Dom;
using AngleSharp.Html.Dom;

namespace Cowlook.Rendering.Html;

/// <summary>The head of a document for the frame, in the order of 10-security, 3.10. The policy has to come first.</summary>
internal static class FrameHead
{
    public static IReadOnlyList<IElement> Create(IHtmlDocument document, string imageSource, string generatedStyle)
    {
        var head = new List<IElement>
        {
            Create(document, "meta", ("http-equiv", "Content-Security-Policy"), ("content", Policy(imageSource))),
            Create(document, "meta", ("name", "referrer"), ("content", "no-referrer")),
            Create(document, "base", ("target", "_blank")),
            Create(document, "style", ("data-cl", "reset"))
        };
        head[^1].TextContent = FrameStyle.Reset;
        if (generatedStyle.Length > 0)
        {
            head.Add(Create(document, "style", ("data-cl", "remote")));
            head[^1].TextContent = generatedStyle;
        }

        return head;
    }

    private static string Policy(string imageSource) =>
        $"default-src 'none'; img-src {imageSource} data:; style-src 'unsafe-inline'; form-action 'none'; base-uri 'none'";

    private static IElement Create(IHtmlDocument document, string name, params ReadOnlySpan<(string Name, string Value)> attributes)
    {
        var element = document.CreateElement(name);
        foreach (var (attribute, value) in attributes)
        {
            element.SetAttribute(attribute, value);
        }

        return element;
    }
}
