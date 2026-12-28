using System.Globalization;
using System.Text.RegularExpressions;
using Cowlook.Core.Rendering;

namespace Cowlook.Rendering.Html;

/// <summary>Finds links that do not lead where they claim to (10-security, 4.6).</summary>
internal static partial class LinkInspector
{
    private const int MaxTextLength = 2_048;

    // Letters of other scripts that look like a Latin one. A label made of them alone imitates a Latin name.
    private const string Lookalikes =
        "\u0430\u0432\u0435\u043A\u043C\u043D\u043E\u0440\u0441\u0442\u0443\u0445\u0455\u0456\u0458\u04CF\u0501\u051B\u051D\u0261"
        + "\u03B1\u03B2\u03B5\u03B9\u03BA\u03BD\u03BF\u03C1\u03C4\u03C5\u03C7\u03F2";

    public static LinkWarningReason? Inspect(Uri target, string visibleText)
    {
        if (target.UserInfo.Length > 0)
        {
            return LinkWarningReason.UserInfo;
        }

        if (target.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6)
        {
            return LinkWarningReason.IpHost;
        }

        if (target.Host.Split('.').Any(IsConfusable))
        {
            return LinkWarningReason.ConfusableHost;
        }

        return ReadHost(visibleText) is { } shown && !IsSameSite(shown, UrlPolicy.Host(target))
            ? LinkWarningReason.TextHostMismatch
            : null;
    }

    /// <summary>The host the reader believes to see, if the text looks like a web address.</summary>
    private static string? ReadHost(string text)
    {
        if (text.Length > MaxTextLength)
        {
            return null;
        }

        // Characters without a shape, such as soft hyphens, would hide the address from here but not from the reader.
        var shown = string.Concat(text.Where(character => char.GetUnicodeCategory(character) != UnicodeCategory.Format)).Trim();
        if (!WebAddress().IsMatch(shown))
        {
            // An address inside a sentence counts only if it says that it is one.
            shown = AddressInText().Match(shown).Value;
            if (shown.Length == 0)
            {
                return null;
            }
        }

        var address = shown.Contains("://", StringComparison.Ordinal) ? shown : "http://" + shown;
        return UrlPolicy.ReadLink(address, null, out var uri) is null ? null : UrlPolicy.Host(uri!);
    }

    // Without the list of public suffixes a subdomain counts as the same site in both directions.
    private static bool IsSameSite(string shown, string actual)
    {
        shown = WithoutWww(shown);
        actual = WithoutWww(actual);
        return shown == actual || actual.EndsWith("." + shown, StringComparison.Ordinal)
            || shown.EndsWith("." + actual, StringComparison.Ordinal);
    }

    private static string WithoutWww(string host) => host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;

    private static bool IsConfusable(string label)
    {
        if (label.StartsWith("xn--", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                label = new IdnMapping().GetUnicode(label);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        if (label.All(char.IsAscii))
        {
            return false;
        }

        var scripts = label.Where(char.IsLetter).Select(ScriptOf).Distinct().ToArray();
        return scripts.Length > 1 && !scripts.All(script => script is Script.Latin or Script.EastAsian)
            || label.Where(char.IsLetter).All(c => Lookalikes.Contains(c, StringComparison.Ordinal));
    }

    private static Script ScriptOf(char c) => c switch
    {
        < '\u0250' or (>= '\u1E00' and <= '\u1EFF') => Script.Latin,
        (>= '\u0370' and <= '\u03FF') or (>= '\u1F00' and <= '\u1FFF') => Script.Greek,
        >= '\u0400' and <= '\u052F' => Script.Cyrillic,
        (>= '\u1100' and <= '\u11FF') or (>= '\u2E80' and <= '\uD7FF') or (>= '\uF900' and <= '\uFAFF') => Script.EastAsian,
        _ => Script.Other
    };

    private enum Script
    {
        Latin,
        Greek,
        Cyrillic,
        EastAsian,
        Other
    }

    [GeneratedRegex(@"^(https?://)?([\p{L}\p{N}_-]+\.)+\p{L}[\p{L}\p{N}-]+(:[0-9]+)?([/?#]\S*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex WebAddress();

    [GeneratedRegex(@"(https?://|\bwww\.)([\p{L}\p{N}_-]+\.)+\p{L}[\p{L}\p{N}-]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex AddressInText();
}
