using System.Globalization;
using System.Text;
using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>
/// Decides about every address in a mail. An address is never passed on as written: it is read, checked and written again from
/// its parts, so that the browser cannot read anything else than what was checked.
/// </summary>
internal static class UrlPolicy
{
    private const string DataPrefix = "data:";
    private const string ContentIdPrefix = "cid:";

    /// <summary>Reads the target of a link: http, https, mailto, tel or a place in the same document.</summary>
    public static string? ReadLink(string value, Uri? baseUri, out Uri? web)
    {
        web = null;
        if (Clean(value) is not { } address)
        {
            return null;
        }

        if (address[0] == '#')
        {
            return address.Length > 1 ? "#" + Escape(address[1..]) : null;
        }

        foreach (var scheme in (ReadOnlySpan<string>)["mailto:", "tel:"])
        {
            if (address.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return address.Length > scheme.Length ? scheme + Escape(address[scheme.Length..]) : null;
            }
        }

        web = ReadWeb(address, baseUri);
        return web is null ? null : Write(web);
    }

    /// <summary>Reads the address of remote content. User information has no place in it.</summary>
    public static Uri? ReadRemote(string value, Uri? baseUri) =>
        Clean(value) is { } address && ReadWeb(address, baseUri) is { UserInfo.Length: 0 } uri ? uri : null;

    /// <summary>Reads the base element. Only an absolute web address counts.</summary>
    public static Uri? ReadBase(string? value) => value is null ? null : ReadRemote(value, null);

    public static string? ReadContentId(string value)
    {
        if (Clean(value) is not { } address || !address.StartsWith(ContentIdPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var id = Uri.UnescapeDataString(address[ContentIdPrefix.Length..]).Trim('<', '>', ' ');
        return IsContentId(id) ? id : null;
    }

    public static bool IsContentId(string id) =>
        id.Length is > 0 and <= 256 && id.All(c => c is > ' ' and < '\x7f' and not ('<' or '>' or '"' or '\\' or '(' or ')'));

    public static string WriteContentId(string id) => ContentIdPrefix + Escape(id);

    public static bool IsData(string value) =>
        value.AsSpan().TrimStart().StartsWith(DataPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Keeps a base64 image whose first bytes are what the address claims, and writes it again from its bytes.</summary>
    public static string? ReadDataImage(string value) =>
        ReadDataImage(value, out var mediaType, out var content)
            ? $"{DataPrefix}{mediaType};base64,{Convert.ToBase64String(content)}"
            : null;

    public static bool ReadDataImage(string value, out string mediaType, out byte[] content)
    {
        (mediaType, content) = ("", []);
        var comma = value.IndexOf(',', StringComparison.Ordinal);
        if (!IsData(value) || comma < 0 || value.Length > RenderPolicy.MaxAttributeLength)
        {
            return false;
        }

        var header = value[..comma].Trim()[DataPrefix.Length..].Split(';', StringSplitOptions.TrimEntries);
        if (header.Length < 2 || !header[^1].Equals("base64", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var declared = header[0].ToLowerInvariant();
        declared = declared == "image/jpg" ? "image/jpeg" : declared;
        try
        {
            // Convert ignores white space, which mail programs like to put between the lines.
            content = Convert.FromBase64String(Uri.UnescapeDataString(value[(comma + 1)..]));
        }
        catch (FormatException)
        {
            return false;
        }

        mediaType = RasterImage.Detect(content) ?? "";
        return mediaType.Length > 0 && mediaType == declared;
    }

    public static string Write(Uri uri)
    {
        var user = uri.UserInfo.Length == 0 ? "" : uri.UserInfo + "@";
        var port = uri.IsDefaultPort ? "" : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        return $"{uri.Scheme}://{user}{Host(uri)}{port}{uri.PathAndQuery}{uri.Fragment}";
    }

    /// <summary>The host as A-label, so that it reads the same everywhere.</summary>
    public static string Host(Uri uri) => uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost.ToLowerInvariant();

    /// <summary>Whether an address lies below another one, whatever its scheme and port. The path is compared by segments.</summary>
    public static bool IsBelow(Uri address, Uri root)
    {
        var path = root.AbsolutePath.TrimEnd('/');
        return Host(address) == Host(root)
            && (address.AbsolutePath == path || address.AbsolutePath.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Does what a browser does first: trims and removes tabs and line breaks. Any other control character spoils the address.
    /// </summary>
    private static string? Clean(string value)
    {
        if (value.Length > RenderPolicy.MaxUrlLength)
        {
            return null;
        }

        var address = value.AsSpan().Trim([' ', '\t', '\r', '\n', '\f']).ToString()
            .Replace("\t", "", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal)
            .Replace("\n", "", StringComparison.Ordinal);
        return address.Length == 0 || address.Any(char.IsControl) ? null : address;
    }

    private static Uri? ReadWeb(string address, Uri? baseUri)
    {
        // A relative address has no scheme. Uri would take "/x" for a file on this system.
        var isAbsolute = address.StartsWith("http:", StringComparison.OrdinalIgnoreCase)
            || address.StartsWith("https:", StringComparison.OrdinalIgnoreCase);
        Uri? uri;
        try
        {
            if (isAbsolute ? !Uri.TryCreate(address, UriKind.Absolute, out uri)
                : baseUri is null || HasScheme(address) || !Uri.TryCreate(baseUri, address, out uri))
            {
                return null;
            }

            return uri is { Scheme: "http" or "https" } && IsHost(uri) && Write(uri).Length <= RenderPolicy.MaxUrlLength ? uri : null;
        }
        catch (Exception exception) when (exception is UriFormatException or ArgumentException)
        {
            // Uri checks an internationalised host only when it is asked for the A-label.
            return null;
        }
    }

    private static bool HasScheme(string address)
    {
        var end = address.AsSpan().IndexOfAny(":/?#");
        return end >= 0 && address[end] == ':';
    }

    private static bool IsHost(Uri uri) => uri.HostNameType switch
    {
        UriHostNameType.IPv4 or UriHostNameType.IPv6 => true,
        UriHostNameType.Dns => Host(uri).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'),
        _ => false
    };

    /// <summary>Encodes what does not belong into an address and leaves existing encodings alone.</summary>
    private static string Escape(string value)
    {
        var target = new StringBuilder(value.Length);
        Span<byte> buffer = stackalloc byte[4];
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune.IsAscii && (char.IsAsciiLetterOrDigit((char)rune.Value) || "-._~:/?#[]@!$&'()*+,;=%".Contains((char)rune.Value)))
            {
                target.Append((char)rune.Value);
                continue;
            }

            foreach (var part in buffer[..rune.EncodeToUtf8(buffer)])
            {
                target.Append('%').Append(part.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return target.ToString();
    }
}
