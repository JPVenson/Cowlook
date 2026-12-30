using System.Globalization;

namespace Cowlook.Client.Core.Services.Help;

/// <summary>
/// The guide for users as the application shows it. It is the same text as in the documentation, and knows only as much of Markdown as
/// the guide needs: headings, paragraphs, lists, names in bold and things to type. A comment in front of a chapter is its name.
/// </summary>
public sealed record HelpBook(string Title, IReadOnlyList<HelpBlock> Lead, IReadOnlyList<HelpChapter> Chapters)
{
    public static HelpBook Parse(string markdown)
    {
        var (title, id) = ("", "");
        List<HelpBlock> lead = [], blocks = lead;
        List<HelpChapter> chapters = [];
        foreach (var line in markdown.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0))
        {
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                title = line[2..];
            }
            else if (line.StartsWith("<!--", StringComparison.Ordinal))
            {
                id = line[4..^3].Trim();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                blocks = [];
                chapters.Add(new(id, line[3..], blocks));
            }
            else
            {
                var isItem = line.StartsWith("- ", StringComparison.Ordinal);
                blocks.Add(new(isItem, Split(isItem ? line[2..] : line)));
            }
        }

        return new(title, lead, chapters);
    }

    /// <summary>The paragraphs that contain every word, under their chapters. A word in the title of a chapter counts for all of it.</summary>
    public IReadOnlyList<HelpChapter> Find(string search)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? [] :
            [.. Chapters.Select(chapter => chapter with { Blocks = [.. chapter.Blocks.Where(block => words.All(word => Contains(block.Text, word) || Contains(chapter.Title, word)))] })
                .Where(chapter => chapter.Blocks.Count > 0)];
    }

    /// <summary>"ubersicht" finds "Übersicht", because not everybody has every key.</summary>
    private static bool Contains(string text, string word) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static List<HelpRun> Split(string line)
    {
        List<HelpRun> runs = [];
        while (line.Length > 0)
        {
            var bold = line.IndexOf("**", StringComparison.Ordinal);
            var code = line.IndexOf('`', StringComparison.Ordinal);
            var isCode = code >= 0 && (bold < 0 || code < bold);
            var (start, mark) = isCode ? (code, "`") : (bold, "**");
            var end = start < 0 ? -1 : line.IndexOf(mark, start + mark.Length, StringComparison.Ordinal);
            if (end < 0)
            {
                runs.Add(new(line));
                break;
            }

            if (start > 0)
            {
                runs.Add(new(line[..start]));
            }

            runs.Add(new(line[(start + mark.Length)..end], isCode ? HelpRunKind.Code : HelpRunKind.Strong));
            line = line[(end + mark.Length)..];
        }

        return runs;
    }
}
