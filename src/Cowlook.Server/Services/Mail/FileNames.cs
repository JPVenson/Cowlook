using System.Text;

namespace Cowlook.Server.Services.Mail;

/// <summary>Names senders give their files, made harmless (architecture/10, section 6).</summary>
internal static class FileNames
{
    private const int MaxBytes = 200;

    /// <param name="maxLength">In characters, with the ending. There is a limit in bytes besides.</param>
    public static string Clean(string name, int maxLength = int.MaxValue)
    {
        var text = new StringBuilder();
        foreach (var sign in name)
        {
            if (sign is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                text.Append('_');
            }
            else if (!char.IsControl(sign) && sign is not ('\u061C' or '\u200E' or '\u200F' or '\u2028' or '\u2029' or '\uFEFF' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069')))
            {
                text.Append(sign);
            }
        }

        var result = text.ToString().Trim().TrimStart('.').TrimEnd('.', ' ');
        var extension = Path.GetExtension(result);
        extension = extension.Length > 20 ? "" : extension;
        while (result.Length > maxLength || Encoding.UTF8.GetByteCount(result) > MaxBytes)
        {
            // The end tells the type, so the middle goes. A pair of surrogates stays together.
            var stem = result[..^extension.Length];
            var length = Math.Max(0, stem.Length - (result.Length > maxLength ? Math.Max(1, result.Length - maxLength) : 8));
            result = stem[..(length > 0 && char.IsHighSurrogate(stem[length - 1]) ? length - 1 : length)] + extension;
        }

        return result.Length == 0 ? "attachment" : result;
    }

    public static string MakeUnique(string name, HashSet<string> taken)
    {
        var (stem, extension) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
        for (var number = 1; !taken.Add(name); number++)
        {
            name = $"{stem} ({number}){extension}";
        }

        return name;
    }
}
