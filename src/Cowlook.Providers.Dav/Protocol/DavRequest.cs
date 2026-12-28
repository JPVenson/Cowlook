using System.Xml.Linq;

namespace Cowlook.Providers.Dav.Protocol;

/// <param name="Method">A constant, never a value from outside.</param>
/// <param name="Path">Normalised, see <see cref="DavPath"/>.</param>
internal sealed record DavRequest(string Method, string Path)
{
    public int? Depth { get; init; }

    public XElement? Xml { get; init; }

    public string? Text { get; init; }

    public string? ContentType { get; init; }

    public string? IfMatch { get; init; }

    /// <summary>Where a MOVE puts the resource. Normalised, on the same server.</summary>
    public string? Destination { get; init; }

    /// <summary>Sends <c>If-None-Match: *</c>.</summary>
    public bool MustNotExist { get; init; }
}
