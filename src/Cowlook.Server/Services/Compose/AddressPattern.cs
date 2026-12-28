namespace Cowlook.Server.Services.Compose;

/// <summary>Addresses and the patterns that cover them: <c>*@domain</c> for a domain, <c>*</c> for everything.</summary>
internal static class AddressPattern
{
    public static bool Covers(string pattern, string address) => pattern == "*"
        || (pattern.StartsWith("*@", StringComparison.Ordinal)
            ? address.EndsWith(pattern[1..], StringComparison.OrdinalIgnoreCase)
            : pattern.Equals(address, StringComparison.OrdinalIgnoreCase));

    public static bool HasTag(string address) => address[..address.LastIndexOf('@')].Contains('+', StringComparison.Ordinal);

    /// <summary>The address without its tag, for comparing with the own ones.</summary>
    public static string WithoutTag(string address)
    {
        var (plus, at) = (address.IndexOf('+', StringComparison.Ordinal), address.LastIndexOf('@'));
        return plus > 0 && plus < at ? address[..plus] + address[at..] : address;
    }

    public static bool IsAddress(string text) => text.Length <= 320 && System.Net.Mail.MailAddress.TryCreate(text, out var parsed) && parsed.Address == text
        && parsed.Host.Contains('.', StringComparison.Ordinal) && text.All(sign => sign > ' ' && sign < 127);
}
