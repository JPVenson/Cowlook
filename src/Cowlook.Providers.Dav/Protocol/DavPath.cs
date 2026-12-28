namespace Cowlook.Providers.Dav.Protocol;

/// <summary>
/// The address of a resource as an absolute path in one spelling. Servers write the same address in different ways, for
/// example with <c>@</c> or with <c>%40</c>. The path is the key of the resource in the cache.
/// </summary>
internal static class DavPath
{
    // Characters that RFC 3986 allows in a segment and Uri.EscapeDataString escapes nevertheless.
    private const string Literal = "@:!$&'()*+,;=";

    /// <returns>Null if the address belongs to another server or is no usable path.</returns>
    public static string? Normalize(string href, Uri baseUrl)
    {
        href = href.Trim();
        if (href.Length == 0 || href.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        if (href[0] != '/')
        {
            if (!Uri.TryCreate(href, UriKind.Absolute, out var absolute) || !IsSameOrigin(absolute, baseUrl))
            {
                return null;
            }

            var authorityEnd = href.IndexOf('/', href.IndexOf("//", StringComparison.Ordinal) + 2);
            href = authorityEnd < 0 ? "/" : href[authorityEnd..];
        }

        var end = href.AsSpan().IndexOfAny('?', '#');
        var segments = (end < 0 ? href : href[..end]).Split('/').Select(Uri.UnescapeDataString).ToList();
        return segments.Exists(segment => segment is "." or ".." || segment.AsSpan().ContainsAnyInRange('\0', '\u001f'))
            ? null
            : string.Join('/', segments.Select(Encode));
    }

    public static bool IsSameOrigin(Uri left, Uri right) =>
        left.Scheme == right.Scheme && left.Port == right.Port && string.Equals(left.IdnHost, right.IdnHost, StringComparison.OrdinalIgnoreCase);

    public static string Encode(string segment)
    {
        var encoded = Uri.EscapeDataString(segment);
        return Literal.Aggregate(encoded, (text, character) =>
            text.Replace(Uri.HexEscape(character), character.ToString(), StringComparison.Ordinal));
    }

    public static string AsCollection(string path) => path.EndsWith('/') ? path : path + "/";

    /// <summary>The collection that holds a resource.</summary>
    public static string Parent(string path)
    {
        var trimmed = path.TrimEnd('/');
        return trimmed[..(trimmed.LastIndexOf('/') + 1)];
    }

    /// <summary>The last segment, decoded.</summary>
    public static string Name(string path) => Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);
}
