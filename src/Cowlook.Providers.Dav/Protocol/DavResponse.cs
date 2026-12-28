using System.Net;
using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <param name="Path">Where the answer came from, after redirects.</param>
internal sealed record DavResponse(HttpStatusCode Status, string Path, byte[] Body)
{
    /// <summary>As it was written. Some servers leave out the quotes.</summary>
    public string? ETag { get; init; }

    /// <summary>The clock of the server.</summary>
    public DateTimeOffset? ServerTime { get; init; }

    public TimeSpan? RetryAfter { get; init; }

    /// <summary>The classes in the DAV header.</summary>
    public IReadOnlyList<string> Compliance { get; init; } = [];

    public IReadOnlyList<string> Methods { get; init; } = [];

    public bool IsSuccess => (int)Status is >= 200 and < 300;

    public bool IsMissing => Status is HttpStatusCode.NotFound or HttpStatusCode.Gone;

    /// <summary>The <c>DAV:error</c> element of a refusal. Its children name the rule that was broken.</summary>
    public XElement? ReadError()
    {
        try
        {
            var root = DavXml.Read(Body);
            return root.Name == DavNames.Dav + "error" ? root : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Whether a refusal names this rule.</summary>
    public bool Violates(string rule) => ReadError()?.Elements().Any(element => element.Name.LocalName == rule) == true;
}
