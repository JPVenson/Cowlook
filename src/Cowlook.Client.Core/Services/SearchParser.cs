using System.Globalization;
using System.Text;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// Understands what somebody types into the search field: words, and conditions such as <c>from:anna</c>, <c>has:attachment</c> or
/// <c>before:2026-12-01</c>, in English and German. What it does not know stays an ordinary word.
/// </summary>
public static class SearchParser
{
    private static readonly string[] Formats = ["yyyy-MM-dd", "yyyy-MM", "yyyy", "d.M.yyyy", "d/M/yyyy"];

    public static MessageFilter Parse(string text)
    {
        var filter = new MessageFilter();
        var words = new List<string>();
        foreach (var token in Split(text))
        {
            var colon = token.IndexOf(':', StringComparison.Ordinal);
            var changed = colon > 0 && colon < token.Length - 1 ? Apply(filter, token[..colon].ToLowerInvariant(), token[(colon + 1)..].Trim('"')) : null;
            if (changed is null)
            {
                words.Add(token.Replace("\"", "", StringComparison.Ordinal));
            }

            filter = changed ?? filter;
        }

        var rest = string.Join(' ', words.Where(word => word.Length != 0));
        return rest.Length == 0 ? filter : filter with { Text = rest };
    }

    /// <summary>Writes conditions as somebody would type them. <see cref="Parse"/> understands the result again.</summary>
    public static string Write(MessageFilter filter, bool isGerman)
    {
        string Name(string english, string german) => isGerman ? german : english;
        string? Of(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : $"{name}:{Quote(value)}";
        string? Mark(bool? isOn, string english, string german) => isOn == true ? Name(english, german) : null;
        return string.Join(' ', new[]
        {
            filter.Text?.Trim(),
            Of(Name("from", "von"), filter.From), Of(Name("to", "an"), filter.To), Of(Name("subject", "betreff"), filter.Subject),
            Mark(filter.HasAttachments, "has:attachment", "hat:anhang"), Mark(filter.HasInvitation, "has:invitation", "hat:einladung"),
            Mark(filter.IsUnread, "is:unread", "ist:ungelesen"), Mark(filter.IsUnread == false, "is:read", "ist:gelesen"),
            Mark(filter.IsFlagged, "is:flagged", "ist:gekennzeichnet"), Mark(filter.IsPinned, "is:pinned", "ist:angeheftet"), Mark(filter.IsImportant, "is:important", "ist:wichtig"),
            Of(Name("category", "kategorie"), filter.Category), Of(Name("after", "nach"), filter.After?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            Of(Name("before", "vor"), filter.Before?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            filter.MinSize is { } size ? $"{Name("larger", "größer")}:{(size % 1024 == 0 ? $"{size / 1024}k" : size.ToString(CultureInfo.InvariantCulture))}" : null
        }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private static string Quote(string value)
    {
        value = value.Trim().Replace("\"", "", StringComparison.Ordinal);
        return value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;
    }

    private static MessageFilter? Apply(MessageFilter filter, string name, string value) => name switch
    {
        "from" or "von" => filter with { From = value },
        "to" or "an" => filter with { To = value },
        "subject" or "betreff" => filter with { Subject = value },
        "category" or "kategorie" => filter with { Category = value },
        "has" or "hat" => value.ToLowerInvariant() switch
        {
            "attachment" or "attachments" or "anhang" or "anhänge" => filter with { HasAttachments = true },
            "invitation" or "einladung" => filter with { HasInvitation = true },
            _ => null
        },
        "is" or "ist" => value.ToLowerInvariant() switch
        {
            "unread" or "ungelesen" => filter with { IsUnread = true },
            "read" or "gelesen" => filter with { IsUnread = false },
            "flagged" or "gekennzeichnet" => filter with { IsFlagged = true },
            "pinned" or "angeheftet" => filter with { IsPinned = true },
            "important" or "wichtig" => filter with { IsImportant = true },
            _ => null
        },
        "after" or "nach" or "since" or "seit" => ReadDate(value) is { } after ? filter with { After = after } : null,
        "before" or "vor" => ReadDate(value) is { } before ? filter with { Before = before } : null,
        "larger" or "größer" => ReadSize(value) is { } size ? filter with { MinSize = size } : null,
        _ => null
    };

    private static DateTimeOffset? ReadDate(string value) =>
        DateTime.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date)) : null;

    private static long? ReadSize(string value)
    {
        value = value.ToLowerInvariant();
        var (unit, length) = value.EndsWith("kb", StringComparison.Ordinal) ? (1024L, 2) : value.EndsWith("mb", StringComparison.Ordinal) ? (1024L * 1024, 2)
            : value.EndsWith('k') ? (1024L, 1) : value.EndsWith('m') ? (1024L * 1024, 1) : (1L, 0);
        return double.TryParse(value[..^length], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) && number < 1_000_000_000 ? (long)(number * unit) : null;
    }

    private static IEnumerable<string> Split(string text)
    {
        var token = new StringBuilder();
        var isQuoted = false;
        foreach (var sign in text)
        {
            isQuoted ^= sign == '"';
            if (char.IsWhiteSpace(sign) && !isQuoted)
            {
                if (token.Length != 0)
                {
                    yield return token.ToString();
                }

                token.Clear();
            }
            else
            {
                token.Append(sign);
            }
        }

        if (token.Length != 0)
        {
            yield return token.ToString();
        }
    }
}
