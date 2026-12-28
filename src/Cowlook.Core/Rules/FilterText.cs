namespace Cowlook.Core.Rules;

/// <summary>Which characters a filter may contain. Whatever passes here can be written into a script.</summary>
public static class FilterText
{
    /// <summary>Text without line breaks and control characters.</summary>
    public static bool IsSingleLine(string text) => IsWellFormed(text) && !text.Any(IsControl);

    /// <summary>Text with line breaks as <c>\n</c> and with tabs, but without other control characters.</summary>
    public static bool IsMultiLine(string text) => IsWellFormed(text) && !text.Any(character => character is not ('\n' or '\t') && char.IsControl(character));

    public static bool IsHeaderName(string name) => name.Length is > 0 and <= 76 && name.All(character => character is > ' ' and < '\x7f' and not ':');

    public static string NormalizeLineBreaks(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static bool IsControl(char character) => char.IsControl(character) || character is '\u2028' or '\u2029';

    // A lone surrogate has no UTF-8 form, and the script would silently contain something else.
    private static bool IsWellFormed(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsSurrogate(text[index]) && !char.IsSurrogatePair(text, index++))
            {
                return false;
            }
        }

        return true;
    }
}
