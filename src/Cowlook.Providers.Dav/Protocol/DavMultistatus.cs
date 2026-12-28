using System.Globalization;
using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <param name="SyncToken">Only in the answer to <c>sync-collection</c>.</param>
/// <param name="IsTruncated">The server has more and expects another request.</param>
internal sealed record DavMultistatus(IReadOnlyList<DavResource> Resources, string? SyncToken, bool IsTruncated)
{
    /// <summary>Reads the body of a 207 answer. Resources of other servers are left out.</summary>
    /// <exception cref="FormatException">The body is no multistatus.</exception>
    public static DavMultistatus Read(byte[] body, string requestPath, Uri baseUrl)
    {
        var root = DavXml.Read(body);
        if (root.Name != DavNames.Dav + "multistatus")
        {
            throw new FormatException("The answer is no multistatus.");
        }

        var resources = new List<DavResource>();
        var isTruncated = false;
        foreach (var response in root.Elements(DavNames.Dav + "response"))
        {
            var status = ReadStatus(response.Element(DavNames.Dav + "status")) ?? 200;
            var properties = new Dictionary<XName, XElement>();
            foreach (var part in response.Elements(DavNames.Dav + "propstat")
                .Where(part => ReadStatus(part.Element(DavNames.Dav + "status")) is null or 200))
            {
                foreach (var property in part.Elements(DavNames.Dav + "prop").Elements())
                {
                    properties.TryAdd(property.Name, property);
                }
            }

            foreach (var href in response.Elements(DavNames.Href))
            {
                if (DavPath.Normalize(href.Value, baseUrl) is not { } path)
                {
                    continue;
                }

                // RFC 6578, 3.6: 507 for the collection itself means that the list is not complete.
                if (status == 507 && path.TrimEnd('/') == requestPath.TrimEnd('/'))
                {
                    isTruncated = true;
                }
                else
                {
                    resources.Add(new(path, status, properties));
                }
            }
        }

        return new(resources, root.Element(DavNames.SyncToken)?.Value.Trim(), isTruncated);
    }

    /// <summary>Reads "HTTP/1.1 404 Not Found".</summary>
    private static int? ReadStatus(XElement? element) =>
        element?.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var code, ..]
        && int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var status) ? status : null;
}
