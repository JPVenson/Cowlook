using System.Globalization;

namespace Cowlook.Client.Core.Services;

/// <summary>Finds the words of a search in a line, so that people see why a message is there.</summary>
public static class SearchHits
{
    /// <summary>One letter would mark half of every line.</summary>
    private const int ShortestWord = 2;
    private const int MostWords = 20;

    /// <returns>Every word somebody looks for, whatever part of a message it is meant for. Empty if nobody searches.</returns>
    public static IReadOnlyList<string> WordsOf(ListView view)
    {
        if (!view.IsSearch)
        {
            return [];
        }

        var filter = SearchParser.Parse(view.Search);
        return [.. new[] { filter.Text, filter.Subject, filter.From, filter.To }.OfType<string>().SelectMany(part => part.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(word => word.Length >= ShortestWord).Distinct(StringComparer.OrdinalIgnoreCase).Take(MostWords)];
    }

    /// <summary>The line in pieces. As the server does, it takes "muller" for "Müller".</summary>
    public static IReadOnlyList<(string Text, bool IsHit)> Split(string line, IReadOnlyList<string> words)
    {
        var pieces = new List<(string, bool)>();
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        for (var position = 0; position < line.Length;)
        {
            var rest = line.AsSpan(position);
            var (start, length) = (-1, 0);
            foreach (var word in words)
            {
                var found = compare.IndexOf(rest, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out var matched);
                if (found >= 0 && matched > 0 && (start < 0 || found < start || (found == start && matched > length)))
                {
                    (start, length) = (found, matched);
                }
            }

            if (start < 0)
            {
                pieces.Add((rest.ToString(), false));
                break;
            }

            if (start > 0)
            {
                pieces.Add((rest[..start].ToString(), false));
            }

            pieces.Add((rest.Slice(start, length).ToString(), true));
            position += start + length;
        }

        return pieces;
    }
}
