namespace Cowlook.Client.Core.Services;

/// <summary>Senders that stand for many addresses: <c>*@domain</c> for a domain, <c>*</c> for all.</summary>
public static class SenderPatterns
{
    public static bool IsPattern(string text) => text.StartsWith('*');

    public static bool Covers(string pattern, string address) => pattern == "*"
        || (IsPattern(pattern) ? address.EndsWith(pattern[1..], StringComparison.OrdinalIgnoreCase) : pattern.Equals(address, StringComparison.OrdinalIgnoreCase));

    public static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

    /// <summary>What somebody can add as a sender: an address or a pattern.</summary>
    public static bool IsSender(string text) => text == "*" || (text.LastIndexOf('*') <= 0 && RecipientParser.IsAddress(text.StartsWith("*@", StringComparison.Ordinal) ? $"x{text[1..]}" : text) && (!IsPattern(text) || text[1] == '@'));
}
