using System.Globalization;
using System.Text;

namespace Cowlook.Core.Rules;

/// <summary>
/// The one form in which rules and forwarding store addresses: a dot-atom local part as typed and the domain as
/// lower-case A-labels. Quoted local parts, comments and address literals are refused.
/// </summary>
public static class MailAddressSyntax
{
    public const int MaxLength = 254;
    private const int MaxLocalLength = 64;
    private const string AtomSymbols = "!#$%&'*+-/=?^_`{|}~";
    private static readonly IdnMapping Idn = new() { UseStd3AsciiRules = true };

    public static bool TryNormalize(string? text, out string address)
    {
        address = "";
        text = text?.Trim() ?? "";
        var at = text.LastIndexOf('@');
        if (at < 1 || !IsLocalPart(text.AsSpan(0, at)) || !TryNormalizeDomain(text[(at + 1)..], out var domain))
        {
            return false;
        }

        address = text[..(at + 1)] + domain;
        return address.Length <= MaxLength;
    }

    public static bool TryNormalizeDomain(string? text, out string domain)
    {
        domain = "";
        if (string.IsNullOrEmpty(text) || text.Length > 253 || text[^1] == '.')
        {
            return false;
        }

        try
        {
            domain = Idn.GetAscii(text.Normalize(NormalizationForm.FormC)).ToLowerInvariant();
            return domain.Length <= 253;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>True for exactly the strings <see cref="TryNormalize"/> produces.</summary>
    public static bool IsNormalized(string? address) => TryNormalize(address, out var normalized) && normalized == address;

    public static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

    /// <summary>Whether both reach the same mailbox. The local part is compared without case, as mail servers do.</summary>
    public static bool AreSame(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool IsLocalPart(ReadOnlySpan<char> local)
    {
        if (local.Length > MaxLocalLength || local[0] == '.' || local[^1] == '.' || local.Contains("..", StringComparison.Ordinal)
            || local.Contains("${", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var character in local)
        {
            if (character != '.' && !char.IsAsciiLetterOrDigit(character) && !AtomSymbols.Contains(character, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
