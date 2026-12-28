using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <summary>One <c>DAV:response</c> of a multistatus answer.</summary>
/// <param name="Status">Of the resource as a whole, or 200 if the answer has a status for each property.</param>
/// <param name="Properties">Only those the server has.</param>
internal sealed record DavResource(string Path, int Status, IReadOnlyDictionary<XName, XElement> Properties)
{
    public string? Text(XName name) =>
        Properties.TryGetValue(name, out var element) && element.Value.Trim() is { Length: > 0 } text ? text : null;

    public bool HasChild(XName property, XName child) =>
        Properties.TryGetValue(property, out var element) && element.Elements(child).Any();

    /// <summary>The addresses in a property, as they were written.</summary>
    public IEnumerable<string> Hrefs(XName property) =>
        Properties.TryGetValue(property, out var element) ? element.Elements(DavNames.Href).Select(item => item.Value.Trim()) : [];
}
