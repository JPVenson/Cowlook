using System.Text;

namespace Cowlook.Rendering.Mime;

/// <summary>Makes a file name out of what a sender wrote (10-security, 6).</summary>
internal static class AttachmentName
{
    private const int MaxBytes = 255;
    private const int MaxExtensionLength = 20;
    private const string Fallback = "attachment";

    public static string Create(MimeNode node)
    {
        var name = Clean(node.FileName);
        return name.Length > 0 ? name : node.MediaType switch
        {
            _ when node.Kind == MimeNodeKind.Message || node.MediaType == "message/rfc822" =>
                Shorten((SubjectOf(node) is { Length: > 0 } subject ? subject : Fallback) + ".eml"),
            "text/calendar" => "invite.ics",
            "text/html" => Fallback + ".html",
            "text/plain" => Fallback + ".txt",
            "image/png" or "image/gif" or "image/webp" => "image." + node.MediaType[6..],
            "image/jpeg" or "image/jpg" => "image.jpg",
            _ => Fallback
        };
    }

    public static string Clean(string? name)
    {
        var target = new StringBuilder();
        foreach (var rune in (name ?? "").EnumerateRunes())
        {
            if (!Rune.IsControl(rune) && !IsHidden(rune) && rune.Value is not ('/' or '\\'))
            {
                target.Append(rune);
            }
        }

        // Enumerating has replaced lone surrogates, which Normalize would refuse.
        return Shorten(target.ToString().Normalize(NormalizationForm.FormC).TrimStart('.', ' ').TrimEnd('.', ' '));
    }

    // Bidirectional controls make "exe.txt" out of "txt.exe". The others are invisible or end a line.
    private static bool IsHidden(Rune rune) => rune.Value is 0x061C or 0x200B or 0x200E or 0x200F or (>= 0x202A and <= 0x202E)
        or 0x2028 or 0x2029 or (>= 0x2066 and <= 0x2069) or 0xFEFF or 0xFFFE or 0xFFFF;

    private static string? SubjectOf(MimeNode node) => Clean(node.Children.FirstOrDefault()?.Headers.Subject);

    /// <summary>Cuts the name in front of its extension, because the extension decides what opens the file.</summary>
    private static string Shorten(string name)
    {
        if (Encoding.UTF8.GetByteCount(name) <= MaxBytes)
        {
            return name;
        }

        var dot = name.LastIndexOf('.');
        var extension = dot > 0 && name.Length - dot <= MaxExtensionLength ? name[dot..] : "";
        var target = new StringBuilder();
        var left = MaxBytes - Encoding.UTF8.GetByteCount(extension);
        foreach (var rune in name.AsSpan(0, name.Length - extension.Length).EnumerateRunes())
        {
            left -= rune.Utf8SequenceLength;
            if (left < 0)
            {
                break;
            }

            target.Append(rune);
        }

        return target.ToString().TrimEnd('.', ' ') + extension;
    }
}
