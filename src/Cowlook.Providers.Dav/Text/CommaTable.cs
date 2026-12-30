using System.Text;

namespace Cowlook.Providers.Dav.Text;

/// <summary>Reads a table as spreadsheets write it (RFC 4180): commas, semicolons or tabs between the values, quotes around those that contain them.</summary>
internal static class CommaTable
{
    private static readonly char[] Separators = [',', ';', '\t'];

    /// <summary>The rows with something in them. What is wrong with quotes is taken as it comes, because nobody can ask.</summary>
    public static IEnumerable<IReadOnlyList<string>> Read(string text)
    {
        // Excel names the separator in a line of its own.
        if (text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase))
        {
            text = text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..];
        }

        var separator = FindSeparator(text);
        var (row, value, isQuoted) = (new List<string>(), new StringBuilder(), false);
        for (var index = 0; index < text.Length; index++)
        {
            var sign = text[index];
            if (isQuoted)
            {
                if (sign != '"')
                {
                    value.Append(sign);
                }
                else if (index + 1 < text.Length && text[index + 1] == '"')
                {
                    value.Append('"');
                    index++;
                }
                else
                {
                    isQuoted = false;
                }
            }
            else if (sign == '"' && value.Length == 0)
            {
                isQuoted = true;
            }
            else if (sign == separator)
            {
                row.Add(value.ToString());
                value.Clear();
            }
            else if (sign is '\r' or '\n')
            {
                row.Add(value.ToString());
                value.Clear();
                if (row.Any(cell => !string.IsNullOrWhiteSpace(cell)))
                {
                    yield return row;
                }

                row = [];
            }
            else
            {
                value.Append(sign);
            }
        }

        row.Add(value.ToString());
        if (row.Any(cell => !string.IsNullOrWhiteSpace(cell)))
        {
            yield return row;
        }
    }

    /// <summary>The one that is most often between the headings.</summary>
    private static char FindSeparator(string text)
    {
        var (counts, isQuoted) = (new int[Separators.Length], false);
        foreach (var sign in text.TakeWhile(sign => isQuoted || sign is not ('\r' or '\n')))
        {
            isQuoted ^= sign == '"';
            if (!isQuoted && Array.IndexOf(Separators, sign) is >= 0 and var known)
            {
                counts[known]++;
            }
        }

        return Separators[Array.IndexOf(counts, counts.Max())];
    }
}
