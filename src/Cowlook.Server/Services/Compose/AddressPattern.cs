namespace Cowlook.Server.Services.Compose;

/// <summary>Addresses and the patterns that cover them: <c>*@domain</c> for a domain, <c>*</c> for everything.</summary>
internal static class AddressPattern
{
    public static bool Covers(string pattern, string address) => pattern == "*"
        || (pattern.StartsWith("*@", StringComparison.Ordinal)
            ? address.EndsWith(pattern[1..], StringComparison.OrdinalIgnoreCase)
            : pattern.Equals(address, StringComparison.OrdinalIgnoreCase));

    public static bool IsPattern(string text) => text.StartsWith('*');

    /// <summary>The sender whose name, signatures and folder an address gets: the one with this address, otherwise the closest pattern.</summary>
    /// <remarks>An address that is only remembered or listed has none of these, and must not hide the pattern that has them.</remarks>
    public static T? Choose<T>(IEnumerable<T> senders, Func<T, (string Pattern, string Origin)> read, string address)
        where T : class => senders.Where(sender => read(sender) is { Origin: not ("remembered" or "listed") } entry && Covers(entry.Pattern, address))
            .MinBy(sender => read(sender).Pattern is var pattern && pattern == "*" ? 2 : IsPattern(pattern) ? 1 : 0);

    /// <summary>Some address a pattern covers and nobody has.</summary>
    public static string CreateExample(string pattern) => $"cowlook-{Guid.NewGuid():N}@{(pattern == "*" ? "cowlook.invalid" : DomainOf(pattern))}";

    public static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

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
