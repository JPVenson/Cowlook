using Cowlook.Core.Rendering;
using MimeKit;
using MimeKit.IO;
using MimeKit.IO.Filters;

namespace Cowlook.Rendering.Mime;

/// <summary>Reads the content of a part out of the raw message.</summary>
internal static class PartContent
{
    public static Stream Open(Stream message, MimeNode node)
    {
        var source = new BoundedStream(message, node.ContentStart, Math.Max(node.ContentStart, node.ContentEnd), leaveOpen: true);
        if (node.Kind != MimeNodeKind.Part || node.Headers.Encoding is ContentEncoding.Unspecified or ContentEncoding.SevenBit
            or ContentEncoding.EightBit or ContentEncoding.Binary)
        {
            return source;
        }

        var decoded = new FilteredStream(source);
        decoded.Add(DecoderFilter.Create(node.Headers.Encoding));
        return decoded;
    }

    /// <summary>Reads at most the given number of bytes. The caller asks for one more than it accepts to notice an excess.</summary>
    public static byte[] Read(Stream message, MimeNode node, int maxBytes)
    {
        using var content = Open(message, node);
        var buffer = new byte[Math.Min(maxBytes, (int)Math.Min(int.MaxValue, Math.Max(0, node.ContentEnd - node.ContentStart) + 4))];
        var length = content.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        return length == buffer.Length ? buffer : buffer[..length];
    }

    /// <summary>The media type of an image as its first bytes tell it, or null.</summary>
    public static string? DetectImage(Stream message, MimeNode node) =>
        RasterImage.Detect(Read(message, node, RasterImage.SignatureLength));

    /// <summary>
    /// The size after decoding, at most two bytes off for base64 with the usual line ends. Nobody waits for the exact one.
    /// </summary>
    public static long EstimateSize(MimeNode node)
    {
        var length = Math.Max(0, node.ContentEnd - node.ContentStart);
        return node.Headers.Encoding == ContentEncoding.Base64 ? Math.Max(0, length - (2L * Math.Max(0, node.Lines - 1))) / 4 * 3 : length;
    }
}
