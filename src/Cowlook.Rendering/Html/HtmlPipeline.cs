using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// The one way from the markup of a sender to a browser or a recipient (10-security, 3.3). It reads with scripting off, checks
/// the budgets, deletes, sanitises, takes the display steps, writes once and verifies what it wrote.
/// </summary>
internal sealed class HtmlPipeline(TimeProvider clock)
{
    /// <param name="sources">
    /// The body parts in reading order. Several exist when a mail program put an attachment between two pieces of text.
    /// </param>
    /// <exception cref="RenderAbortException">A budget was exceeded, or the result was refused.</exception>
    public PipelineResult Run(IReadOnlyList<string> sources, PipelineRequest request)
    {
        try
        {
            return RunSteps(sources, request);
        }
        catch (Exception exception) when (exception is not (RenderAbortException or HostAddressException or OutOfMemoryException))
        {
            // The libraries are fed with hostile input all day. Whatever they throw concerns this one body.
            throw new RenderAbortException(RenderState.Unsafe, exception);
        }
    }

    private PipelineResult RunSteps(IReadOnlyList<string> sources, PipelineRequest request)
    {
        var started = clock.GetTimestamp();
        var counter = new RenderCounter();
        var post = new PostPass(request, counter);
        IHtmlDocument? document = null;
        foreach (var source in sources)
        {
            var part = Clean(source, request, counter, started, out var baseUri);
            if (sources.Count > 1 || request.Profile != RenderProfile.Read)
            {
                WrapBody(part, isAlways: sources.Count > 1);
            }

            post.Read(part, baseUri);
            CheckTime(request, started);
            if (document is null)
            {
                document = part;
            }
            else
            {
                Append(document, part);
            }
        }

        document ??= Dom.Parse("");
        post.Finish();
        CheckTime(request, started);
        var result = request.Profile == RenderProfile.Read
            ? WriteDocument(document, request, post)
            : WriteFragment(document, request, post);
        CheckTime(request, started);
        return new(result, post.HasOwnColours, post.References.ToContent(), post.Warnings, post.Images.Used,
            post.Images.ContentIds, counter.WasReduced, counter.Removed,
            new(counter.Elements, counter.RemovedElements, counter.RemovedAttributes, counter.RemovedStyles, counter.Links));
    }

    /// <summary>
    /// Sanitises until writing and reading the tree no longer changes it. Unwrapping an element can leave a tree that no parser
    /// would build, such as a paragraph inside a paragraph; a browser would then see something that was never checked.
    /// </summary>
    private IHtmlDocument Clean(string source, PipelineRequest request, RenderCounter counter, long started, out Uri? baseUri)
    {
        baseUri = null;
        for (var round = 0; round < RenderPolicy.MaxRounds; round++)
        {
            using var document = Dom.ParseWithStyles(source);

            // Later rounds see what the first one left and must not use up the budgets again.
            var used = round == 0 ? counter : new RenderCounter();
            CheckTree(document, used);
            CheckTime(request, started);
            if (request.Profile == RenderProfile.OutgoingBody)
            {
                StyleInliner.Run(document, used);
            }

            var prePass = new PrePass(document, request, used);
            prePass.Run();
            baseUri ??= prePass.BaseUri;
            Sanitizer.Clean(document, baseUri, used);
            CheckTime(request, started);

            source = Dom.Write(document);
            var plain = Dom.Parse(source);
            if (Dom.IsSame(document.DocumentElement, plain.DocumentElement))
            {
                return plain;
            }

            CheckTime(request, started);
        }

        throw new RenderAbortException(RenderState.Unsafe);
    }

    private static void CheckTree(IHtmlDocument document, RenderCounter counter)
    {
        foreach (var (node, depth) in Dom.Walk(document))
        {
            counter.Nodes++;
            if (node is IElement element)
            {
                counter.Elements++;
                counter.AttributeChars += element.Attributes.Sum(attribute => (long)attribute.Name.Length + attribute.Value.Length);
                if (element.Attributes.Length > RenderPolicy.MaxAttributesPerElement)
                {
                    throw new RenderAbortException(RenderState.TooComplex);
                }
            }

            if (depth > RenderPolicy.MaxDepth || counter.Nodes > RenderPolicy.MaxNodes || counter.Elements > RenderPolicy.MaxElements
                || counter.AttributeChars > RenderPolicy.MaxAttributeChars)
            {
                throw new RenderAbortException(RenderState.TooComplex);
            }
        }
    }

    private void CheckTime(PipelineRequest request, long started)
    {
        // Text is limited in size and there is nothing left to show instead of it.
        if (!request.IsText && clock.GetElapsedTime(started) > RenderPolicy.MaxTime)
        {
            throw new RenderAbortException(RenderState.TooComplex);
        }
    }

    /// <summary>
    /// Moves the content of the body into an element that takes over its appearance, so that it can stand beside other content.
    /// A body without any appearance needs no such element, unless there is other content for sure.
    /// </summary>
    private static void WrapBody(IHtmlDocument document, bool isAlways)
    {
        var body = document.Body!;
        foreach (var name in (ReadOnlySpan<string>)["lang", "dir"])
        {
            if (document.DocumentElement.GetAttribute(name) is { } value && !body.HasAttribute(name))
            {
                body.SetAttribute(name, value);
            }
        }

        if (body.Attributes.Length == 0 && !isAlways)
        {
            return;
        }

        var wrapper = document.CreateElement("div");
        foreach (var name in (ReadOnlySpan<string>)["id", "class", "style", "lang", "dir", "background"])
        {
            if (body.GetAttribute(name) is { } value)
            {
                body.RemoveAttribute(name);
                if (name != "background")
                {
                    wrapper.SetAttribute(name, value);
                }
            }
        }

        var colours = new List<CssDeclaration>();
        foreach (var (attribute, property) in (ReadOnlySpan<(string, string)>)[("bgcolor", "background-color"), ("text", "color")])
        {
            if (body.GetAttribute(attribute) is { } value && ColourRule.ToDeclaration(value) is { Count: > 0 } colour)
            {
                colours.Add(new(property, colour, IsImportant: false));
            }

            body.RemoveAttribute(attribute);
        }

        if (colours.Count > 0)
        {
            // Attributes are weaker than declarations, so they come first.
            wrapper.SetAttribute("style", CssWriter.Write(colours) + wrapper.GetAttribute("style"));
        }

        Dom.MoveChildren(body, wrapper);
        body.AppendChild(wrapper);
    }

    private static void Append(IHtmlDocument document, IHtmlDocument part)
    {
        foreach (var style in part.Head!.Children.ToArray())
        {
            document.Head!.AppendChild(style);
        }

        Dom.MoveChildren(part.Body!, document.Body!);
    }

    private static string WriteDocument(IHtmlDocument document, PipelineRequest request, PostPass post)
    {
        var head = document.Head!;
        var sender = head.ChildNodes.ToArray();
        Dom.Remove(sender);
        var generated = FrameStyle.WriteGenerated(post.BackgroundAttributes, post.References.Addresses);
        foreach (var element in FrameHead.Create(document, HostAddress.CheckSource(request.ImageSource), generated))
        {
            head.AppendChild(element);
        }

        foreach (var node in sender)
        {
            head.AppendChild(node);
        }

        if (post.References.Addresses.Count > 0)
        {
            document.DocumentElement.SetAttribute("data-cl-images", "on");
        }

        var html = Dom.WriteDocument(document);
        Verify(html, html, document.DocumentElement, parsed => parsed.DocumentElement, request, post, generated);
        return html;
    }

    private static string WriteFragment(IHtmlDocument document, PipelineRequest request, PostPass post)
    {
        var body = document.Body!;
        var first = body.FirstChild;
        if (first is IText { Data: var text } start)
        {
            // White space in front of everything gets lost when the fragment is read as a document the next time.
            start.Data = text.TrimStart(' ', '\t', '\n', '\f');
        }

        foreach (var style in document.Head!.Children.ToArray())
        {
            body.InsertBefore(style, first);
        }

        // Its appearance moved into the content before. What is left has no meaning without a body.
        foreach (var name in body.Attributes.Select(attribute => attribute.Name).ToArray())
        {
            body.RemoveAttribute(name);
        }

        var html = Dom.WriteContent(body);
        Verify(html, "<html><head></head><body>" + html + "</body></html>", body, parsed => parsed.Body!, request, post, generated: "");
        return html;
    }

    private static void Verify(string html, string document, INode written, Func<IHtmlDocument, INode> select,
        PipelineRequest request, PostPass post, string generated)
    {
        if (html.Length > (request.IsText ? RenderPolicy.MaxTextOutputLength : RenderPolicy.MaxOutputLength))
        {
            throw new RenderAbortException(RenderState.TooComplex);
        }

        // The type of the document is part of a full document already. A second one is ignored by every parser.
        var parsed = Dom.Parse(document);
        if (!Dom.IsSame(written, select(parsed)) || !new OutputVerifier(request, post, generated).IsSafe(parsed))
        {
            throw new RenderAbortException(RenderState.Unsafe);
        }
    }
}
