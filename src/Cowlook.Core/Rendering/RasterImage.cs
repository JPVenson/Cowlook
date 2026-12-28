namespace Cowlook.Core.Rendering;

/// <summary>Recognises the four image types that may be shown inline.</summary>
public static class RasterImage
{
    /// <summary>The number of leading bytes <see cref="Detect"/> looks at.</summary>
    public const int SignatureLength = 12;

    /// <summary>Returns the media type, or null for everything else, SVG included.</summary>
    public static string? Detect(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        if (start.StartsWith("GIF87a"u8) || start.StartsWith("GIF89a"u8))
        {
            return "image/gif";
        }

        return start.Length >= SignatureLength && start.StartsWith("RIFF"u8) && start[8..].StartsWith("WEBP"u8)
            ? "image/webp"
            : null;
    }
}
