using System.Globalization;
using System.Text;

namespace Cowlook.Core.Mail;

/// <summary>One way of folding for what is stored and what is typed: no case and no accents.</summary>
public static class SearchText
{
    public static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var sign in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(sign) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            result.Append(sign == 'ß' ? "ss" : char.ToLowerInvariant(sign).ToString());
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <returns>The folded words of what somebody typed, or null if there are none.</returns>
    public static IReadOnlyList<string>? ToWords(string? text) =>
        Fold(text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } words ? words.Distinct().Take(20).ToArray() : null;
}
