using System.Globalization;

namespace Cowlook.Core.Dmarc;

public static class DmarcDomains
{
    private static readonly IdnMapping Idn = new();

    /// <returns>In lower case, with umlauts in their ASCII form and without the dot at the end. Null if it can be no domain.</returns>
    public static string? Normalize(string? text)
    {
        text = text?.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrEmpty(text) || text.Length > 253)
        {
            return null;
        }

        try
        {
            text = text.All(char.IsAscii) ? text : Idn.GetAscii(text);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return text.Split('.').All(label => label.Length is > 0 and <= 63 && label.All(sign => char.IsAsciiLetterOrDigit(sign) || sign is '-' or '_')) ? text : null;
    }

    /// <summary>The same one, or one below the other. DMARC lets these count for each other, unless the owner wants it strictly.</summary>
    public static bool AreRelated(string one, string other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);
        return one == other || one.EndsWith($".{other}", StringComparison.Ordinal) || other.EndsWith($".{one}", StringComparison.Ordinal);
    }
}
