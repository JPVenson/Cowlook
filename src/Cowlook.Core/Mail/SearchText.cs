using System.Globalization;
using System.Text;

namespace Cowlook.Core.Mail;

/// <summary>One way of folding for what is stored and what is typed: no case and no accents.</summary>
public static class SearchText
{
    public static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var sign in Repair(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(sign) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            result.Append(sign == 'ß' ? "ss" : char.ToLowerInvariant(sign).ToString());
        }

        return result.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The normalisation throws at half a pair of surrogates and at U+FFFE, and anybody can send or type these.</summary>
    private static string Repair(string text) =>
        Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text)).Replace("\uFFFE", "", StringComparison.Ordinal);

    /// <returns>The folded words of what somebody typed, or null if there are none.</returns>
    public static IReadOnlyList<string>? ToWords(string? text) =>
        Fold(text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } words ? words.Distinct().Take(20).ToArray() : null;
}
