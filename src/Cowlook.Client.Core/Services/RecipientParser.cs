using System.Text;
using System.Text.RegularExpressions;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>Reads what people type or paste into an address field (specs/ui-03, section 6.4).</summary>
public static partial class RecipientParser
{
    private const int MaxItems = 500;

    public static bool IsAddress(string text) => text.Length <= 320 && Address().IsMatch(text);

    /// <summary>
    /// Every address becomes one entry. What is none stays as an entry of its own, so that nothing disappears without a word.
    /// </summary>
    public static IReadOnlyList<MailAddress> Parse(string text)
    {
        var result = new List<MailAddress>();
        var pending = "";
        foreach (var piece in Split(text).SelectMany(SplitAtSpaces))
        {
            // "Last, First <a@b.org>" was cut at its comma. The part without an address belongs to the name of the next.
            var candidate = pending.Length == 0 ? piece : $"{pending}, {piece}";
            if (Read(candidate) is { } address)
            {
                result.Add(address);
                pending = "";
            }
            else if (Read(piece) is { } alone)
            {
                result.Add(new(null, pending));
                result.Add(alone);
                pending = "";
            }
            else
            {
                pending = candidate;
            }
        }

        if (pending.Length != 0)
        {
            result.Add(new(null, pending));
        }

        return [.. result.Take(MaxItems)];
    }

    private static MailAddress? Read(string text)
    {
        text = text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? Uri.UnescapeDataString(text[7..].Split('?')[0]) : text;
        if (WithBrackets().Match(text) is { Success: true } match)
        {
            var name = match.Groups["name"].Value.Trim().Trim('"', '\'').Replace("\\\"", "\"", StringComparison.Ordinal).Trim();
            return IsAddress(match.Groups["address"].Value) ? new(name.Length == 0 ? null : name, match.Groups["address"].Value) : null;
        }

        if (WithComment().Match(text) is { Success: true } comment && IsAddress(comment.Groups["address"].Value))
        {
            return new(comment.Groups["name"].Value.Trim(), comment.Groups["address"].Value);
        }

        return IsAddress(text) ? new(null, text) : null;
    }

    private static IEnumerable<string> Split(string text)
    {
        var piece = new StringBuilder();
        var isQuoted = false;
        foreach (var sign in text)
        {
            isQuoted ^= sign == '"';
            if (sign is ';' or '\r' or '\n' or '\t' || (sign == ',' && !isQuoted))
            {
                isQuoted = false;
                if (piece.ToString().Trim() is { Length: > 0 } done)
                {
                    yield return done;
                }

                piece.Clear();
            }
            else
            {
                piece.Append(sign);
            }
        }

        if (piece.ToString().Trim() is { Length: > 0 } last)
        {
            yield return last;
        }
    }

    /// <summary>Bare addresses with nothing but spaces between them.</summary>
    private static IEnumerable<string> SplitAtSpaces(string piece)
    {
        var words = piece.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && words.All(IsAddress) ? words : [piece];
    }

    [GeneratedRegex(@"^[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+@([\p{L}\p{N}]([\p{L}\p{N}-]*[\p{L}\p{N}])?\.)+[\p{L}\p{N}-]{2,}$")]
    private static partial Regex Address();

    [GeneratedRegex(@"^(?<name>[^<]*)<\s*(?<address>[^<>\s]+)\s*>$")]
    private static partial Regex WithBrackets();

    [GeneratedRegex(@"^(?<address>\S+)\s*\((?<name>[^()]*)\)$")]
    private static partial Regex WithComment();
}
