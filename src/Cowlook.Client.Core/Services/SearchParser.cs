using System.Globalization;
using System.Text;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// Understands what somebody types into the search field: words, and conditions such as <c>from:anna</c>, <c>has:attachment</c>,
/// <c>before:2026-12-01</c> or <c>after:7d</c>, in English and German. What it does not know stays an ordinary word.
/// </summary>
public static class SearchParser
{
    private static readonly string[] AfterNames = ["after", "nach", "since", "seit"];
    private static readonly string[] BeforeNames = ["before", "vor"];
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
    /// <param name="former">What stood there before. A day that is still the same stays as it was typed, so <c>after:7d</c> does not become a date.</param>
    public static string Write(MessageFilter filter, bool isGerman, string former = "")
    {
        string Name(string english, string german) => isGerman ? german : english;
        string? Of(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : $"{name}:{Quote(value)}";
        string? Mark(bool? isOn, string english, string german) => isOn == true ? Name(english, german) : null;
        return string.Join(' ', new[]
        {
            filter.Text?.Trim(),
            Of(Name("from", "von"), filter.From), Of(Name("to", "an"), filter.To), Mark(filter.IsToMe, "to:me", "an:mich"), Of(Name("subject", "betreff"), filter.Subject),
            Of(Name("file", "datei"), filter.FileName), Mark(filter.HasAttachments, "has:attachment", "hat:anhang"), Mark(filter.HasInvitation, "has:invitation", "hat:einladung"),
            Mark(filter.IsUnread, "is:unread", "ist:ungelesen"), Mark(filter.IsUnread == false, "is:read", "ist:gelesen"),
            Mark(filter.IsFlagged, "is:flagged", "ist:gekennzeichnet"), Mark(filter.IsPinned, "is:pinned", "ist:angeheftet"), Mark(filter.IsImportant, "is:important", "ist:wichtig"),
            Of(Name("category", "kategorie"), filter.Category), Of(Name("after", "nach"), Day(filter.After, AfterNames)), Of(Name("before", "vor"), Day(filter.Before, BeforeNames)),
            filter.MinSize is { } size ? $"{Name("larger", "größer")}:{(size % 1024 == 0 ? $"{size / 1024}k" : size.ToString(CultureInfo.InvariantCulture))}" : null
        }.Where(part => !string.IsNullOrEmpty(part)));

        string? Day(DateTimeOffset? date, string[] names) => date is null ? null
            : Split(former).Select(token => token.Split(':', 2)).LastOrDefault(parts => parts.Length == 2 && names.Contains(parts[0].ToLowerInvariant()) && ReadDate(parts[1]) == date)?[1]
                ?? date.Value.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string Quote(string value)
    {
        value = value.Trim().Replace("\"", "", StringComparison.Ordinal);
        return value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;
    }

    private static MessageFilter? Apply(MessageFilter filter, string name, string value) => name switch
    {
        "from" or "von" => filter with { From = value },
        "to" or "an" when value.ToLowerInvariant() is "me" or "mich" => filter with { IsToMe = true },
        "to" or "an" => filter with { To = value },
        "subject" or "betreff" => filter with { Subject = value },
        "file" or "filename" or "datei" => filter with { FileName = value },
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
        ReadDay(value.ToLowerInvariant()) is { } date ? new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date)) : null;

    /// <summary>A date, or one that moves along: <c>today</c>, <c>7d</c>, <c>2w</c>, <c>1y</c> ago. A month would be written like minutes, and four weeks say the same.</summary>
    private static DateTime? ReadDay(string value) => value switch
    {
        "today" or "heute" => DateTime.Today,
        "yesterday" or "gestern" => DateTime.Today.AddDays(-1),
        [.. { Length: > 0 and <= 4 } count, 'd' or 't'] when TryCount(count, out var days) => DateTime.Today.AddDays(-days),
        [.. { Length: > 0 and <= 3 } count, 'w'] when TryCount(count, out var weeks) => DateTime.Today.AddDays(-7 * weeks),
        [.. { Length: > 0 and <= 2 } count, 'y' or 'j'] when TryCount(count, out var years) => DateTime.Today.AddYears(-years),
        _ => DateTime.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null
    };

    private static bool TryCount(string text, out int count) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);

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
