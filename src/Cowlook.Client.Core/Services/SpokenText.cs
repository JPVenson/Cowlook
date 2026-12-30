using System.Text.RegularExpressions;

namespace Cowlook.Client.Core.Services;

/// <summary>A message as somebody would read it to somebody else: without what was quoted, and without addresses letter by letter.</summary>
public static partial class SpokenText
{
    /// <summary>Some browsers stop in the middle of a longer piece.</summary>
    private const int LongestPart = 220;

    private static readonly string[] GermanWords = ["der", "die", "das", "und", "ist", "nicht", "ich", "sie", "wir", "mit", "für", "auf", "ein", "eine", "zu", "den", "von"];
    private static readonly string[] EnglishWords = ["the", "and", "is", "not", "you", "we", "with", "for", "on", "a", "to", "of", "in", "that", "this", "are", "be"];

    /// <summary>Sentences in their order. Who it is from and the subject come first.</summary>
    public static IReadOnlyList<string> From(string? sender, string? subject, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').Where(line => !line.TrimStart().StartsWith('>'));
        var whole = WebAddress().Replace(string.Join('\n', lines), "$1");
        return [.. new[] { sender, subject }.Concat(whole.Split('\n')).OfType<string>().SelectMany(line => Sentences().Split(line)).Select(part => part.Trim())
            .Where(part => part.Any(char.IsLetterOrDigit)).SelectMany(Shorten)];
    }

    /// <summary><c>de</c> or <c>en</c>, by the small words. Nobody says in which language a message is.</summary>
    /// <param name="fallback">What it is if the words do not tell.</param>
    public static string GuessLanguage(string text, string fallback)
    {
        var words = Words().Matches(text).Take(400).Select(word => word.Value.ToLowerInvariant()).ToList();
        var (german, english) = (words.Count(GermanWords.Contains), words.Count(EnglishWords.Contains));
        return german == english ? fallback : german > english ? "de" : "en";
    }

    private static IEnumerable<string> Shorten(string part)
    {
        while (part.Length > LongestPart)
        {
            var end = part.LastIndexOf(' ', LongestPart);
            end = end <= 0 ? LongestPart : end;
            yield return part[..end];
            part = part[end..].Trim();
        }

        yield return part;
    }

    [GeneratedRegex(@"https?://(?:www\.)?([^/\s>)]+)[^\s>)]*", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex Sentences();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Words();
}
