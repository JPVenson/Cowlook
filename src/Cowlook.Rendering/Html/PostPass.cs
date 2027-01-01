using System.Collections.Frozen;
using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using Cowlook.Core.Rendering;
using Cowlook.Rendering.Css;

namespace Cowlook.Rendering.Html;

/// <summary>
/// The steps after the sanitiser (10-security, 3.3, P6): addresses, links, tracking images, colours, styles. It changes
/// attributes and styles. The only elements it replaces are the images an editor cannot show.
/// </summary>
internal sealed class PostPass
{
    private static readonly string[] ColourAttributes = ["bgcolor", "color", "text", "link", "vlink", "alink"];
    private static readonly FrozenSet<string> EditorClasses =
        FrozenSet.Create(StringComparer.Ordinal, "cowlook-signature", "cowlook-quote");

    private readonly PipelineRequest _request;
    private readonly RenderCounter _counter;
    private readonly RemoteReferences _references;
    private readonly InlineImages _images;
    private readonly OutgoingAddresses _outgoing;
    private readonly StylePass _styles;
    private readonly List<LinkWarning> _warnings = [];
    private readonly List<(IElement Element, string Name)> _defaultColours = [];
    private readonly HashSet<int> _backgroundAttributes = [];
    private readonly Dictionary<INode, INode?> _replacements = [];

    public PostPass(PipelineRequest request, RenderCounter counter)
    {
        _request = request;
        _counter = counter;
        _references = new(request.RemoteImageUrl);
        _images = new(request);
        _outgoing = new(request.Outgoing);
        _styles = new(request, _references, _images, _outgoing, counter);
    }

    public bool HasOwnColours => _styles.HasOwnColours;

    public RemoteReferences References => _references;

    public InlineImages Images => _images;

    public IReadOnlyList<LinkWarning> Warnings => _warnings;

    /// <summary>The remote backgrounds that came from attributes. The document needs a rule for each.</summary>
    public IReadOnlyCollection<int> BackgroundAttributes => _backgroundAttributes;

    public void Read(IHtmlDocument document, Uri? baseUri)
    {
        foreach (var element in Dom.Elements(document))
        {
            if (element.LocalName == "style")
            {
                RemoveAttributes(element, _ => true);
                _styles.ReadSheet(element, baseUri);
                continue;
            }

            CheckAttributes(element);
            _styles.ReadInline(element, baseUri);
            ReadColours(element);
            ReadBackground(element, baseUri);
            if (element.LocalName is "a" or "area")
            {
                ReadLink(element, baseUri);
            }
            else if (element.LocalName == "img")
            {
                ReadImage(element, baseUri);
            }
        }
    }

    /// <summary>Writes what depends on the whole message. Nothing may be read afterwards.</summary>
    public void Finish()
    {
        _styles.Write();
        if (_request.Profile == RenderProfile.Read && !HasOwnColours)
        {
            foreach (var (element, name) in _defaultColours)
            {
                element.RemoveAttribute(name);
            }
        }

        Dom.Replace(_replacements);
    }

    private void CheckAttributes(IElement element)
    {
        RemoveAttributes(element, attribute => element.LocalName switch
        {
            "html" => attribute.Name is not ("lang" or "dir"),
            _ => !RenderPolicy.IsAttributeAllowed(element.LocalName, attribute.Name) || !IsMeaningful(attribute)
        });
        if (_request.Profile == RenderProfile.OutgoingBody && element.GetAttribute("class") is { } classes)
        {
            element.SetAttribute("class", string.Join(' ', classes.Split(' ').Where(EditorClasses.Contains)));
        }
    }

    private bool IsMeaningful(IAttr attribute) => attribute.Name switch
    {
        "id" or "name" => attribute.Value.Length is > 0 and <= RenderPolicy.MaxNameLength
            && _request.Profile is RenderProfile.Read or RenderProfile.OutgoingQuote,
        "class" => attribute.Value.Length is > 0 and <= RenderPolicy.MaxNameLength
            && (_request.Profile != RenderProfile.OutgoingBody ? _request.Profile != RenderProfile.EditorQuote
                : attribute.Value.Split(' ').Any(EditorClasses.Contains)),
        "role" => RenderPolicy.Roles.Contains(attribute.Value),
        "usemap" => attribute.Value.StartsWith('#'),
        _ => true
    };

    private void RemoveAttributes(IElement element, Func<IAttr, bool> isRemoved)
    {
        foreach (var name in element.Attributes.Where(isRemoved).Select(attribute => attribute.Name).ToArray())
        {
            element.RemoveAttribute(name);
            _counter.RemovedAttributes++;
        }
    }

    private void ReadColours(IElement element)
    {
        foreach (var name in ColourAttributes)
        {
            if (element.GetAttribute(name) is not { } value)
            {
                continue;
            }

            var fact = ColourRule.ClassifyAttribute(name, value);
            _styles.Note(fact);
            if (fact is not (ColourFact.Own or ColourFact.None))
            {
                _defaultColours.Add((element, name));
            }
        }
    }

    private void ReadBackground(IElement element, Uri? baseUri)
    {
        if (element.GetAttribute("background") is not { } value)
        {
            return;
        }

        _styles.Note(ColourFact.Own);
        element.RemoveAttribute("background");
        if (_request.Profile == RenderProfile.Read)
        {
            if (UrlPolicy.ReadRemote(value, baseUri) is { } target
                && _references.Register(RemoteReferenceKind.Background, target) is { } index)
            {
                element.SetAttribute("data-cl-b", index.ToString(CultureInfo.InvariantCulture));
                _backgroundAttributes.Add(index);
            }
        }
        else if (_request.IsOutgoing && ReadOutgoingImage(value, baseUri) is { } address)
        {
            element.SetAttribute("background", address);
        }
    }

    private void ReadLink(IElement element, Uri? baseUri)
    {
        if (element.GetAttribute("href") is not { } value)
        {
            return;
        }

        element.RemoveAttribute("href");
        if (_request.WithoutLinks)
        {
            return;
        }

        var address = ++_counter.Links <= RenderPolicy.MaxLinks ? UrlPolicy.ReadLink(value, baseUri, out var target) : NoLink(out target);
        if (address is null || (target is not null && _request.IsOutgoing && _outgoing.IsOwn(target)))
        {
            _counter.WasReduced = true;
            _counter.Note("href");
            return;
        }

        element.SetAttribute("href", address);
        if (_request.IsOutgoing)
        {
            return;
        }

        if (address[0] == '#')
        {
            element.SetAttribute("target", "_self");
            return;
        }

        element.SetAttribute("target", "_blank");
        element.SetAttribute("rel", "noopener noreferrer");

        // The tooltip is the one place where every browser shows the whole target, so a sender does not get to write it.
        element.SetAttribute("title", address.Length > LinkTitle.MaxLength ? LinkTitle.Shorten(address) : address);
        if (_request.MailLink is { } write && address.StartsWith("mailto:", StringComparison.Ordinal))
        {
            element.SetAttribute("href", write(address));
        }

        if (_request.Profile == RenderProfile.Read && target is not null
            && LinkInspector.Inspect(target, element.TextContent) is { } reason)
        {
            _warnings.Add(new(_warnings.Count + 1, reason, UrlPolicy.Host(target)));
            element.SetAttribute("data-cl-w", _warnings.Count.ToString(CultureInfo.InvariantCulture));
            if (_request.WarnedLink is { } ask)
            {
                element.SetAttribute("href", ask(address, element.TextContent, reason));
            }
        }
    }

    private static string? NoLink(out Uri? target)
    {
        target = null;
        return null;
    }

    private void ReadImage(IElement element, Uri? baseUri)
    {
        if (_request.IsOutgoing && !_outgoing.AllowsPictures)
        {
            ReplaceByText(element);
            _counter.WasReduced = true;
            return;
        }

        var value = element.GetAttribute("src");
        element.RemoveAttribute("src");
        if (value is not null)
        {
            if (_request.IsOutgoing)
            {
                SetSource(element, ReadOutgoingImage(value, baseUri));
                _counter.WasReduced |= !element.HasAttribute("src");
            }
            else if (UrlPolicy.ReadContentId(value) is { } contentId)
            {
                SetSource(element, _images.Resolve(contentId));
            }
            else if (UrlPolicy.IsData(value))
            {
                SetSource(element, _images.ResolveData(value));
            }
            else if (_request.Profile == RenderProfile.Read && UrlPolicy.ReadRemote(value, baseUri) is { } target)
            {
                ReadRemoteImage(element, target);
            }
        }

        if (_request.Profile == RenderProfile.EditorQuote && !element.HasAttribute("src"))
        {
            ReplaceByText(element);
        }
    }

    private void ReplaceByText(IElement image)
    {
        var text = image.GetAttribute("alt");
        _replacements.Add(image, string.IsNullOrWhiteSpace(text) ? null : image.Owner!.CreateTextNode(text));
    }

    private void ReadRemoteImage(IElement element, Uri target)
    {
        if (TrackerRule.IsTracker(element, _styles))
        {
            _references.Trackers++;
        }
        else if (_references.Register(RemoteReferenceKind.Image, target) is { } index)
        {
            element.SetAttribute("data-cl-r", index.ToString(CultureInfo.InvariantCulture));
            SetSource(element, _references.Addresses.GetValueOrDefault(index));
        }
    }

    private string? ReadOutgoingImage(string value, Uri? baseUri)
    {
        if ((UrlPolicy.ReadContentId(value) ?? _outgoing.ContentIdOf(value)) is { } contentId)
        {
            return _images.Resolve(contentId);
        }

        if (UrlPolicy.IsData(value))
        {
            return _images.ResolveData(value);
        }

        return UrlPolicy.ReadRemote(value, baseUri) is { } target && !_outgoing.IsOwn(target) ? UrlPolicy.Write(target) : null;
    }

    private static void SetSource(IElement element, string? address)
    {
        if (address is not null)
        {
            element.SetAttribute("src", address);
        }
    }
}
