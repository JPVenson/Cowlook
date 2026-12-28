using System.Globalization;
using Cowlook.Core.Rendering;
using MimeKit;

namespace Cowlook.Rendering.Compose;

/// <summary>
/// Checks every value that becomes a header (SI-14). The library would encode most of them safely, but a value with a line
/// break is an attack or a bug, and neither should be sent.
/// </summary>
internal static class HeaderValues
{
    private const int MaxReferences = 50;

    public static string Text(string value, string field) =>
        value.Any(IsForbidden) ? throw new ComposeException(ComposeError.InvalidHeader, field) : value;

    public static MailboxAddress Address(OutgoingAddress address, string field)
    {
        var name = string.IsNullOrWhiteSpace(address.Name) ? null : Text(address.Name.Trim(), field);
        if (Text(address.Address, field) is var text && MailboxAddress.TryParse(text, out var parsed)
            && string.IsNullOrEmpty(parsed.Name) && parsed.Route.Count == 0 && parsed.LocalPart.Length > 0
            && parsed.LocalPart.All(char.IsAscii) && IsDomain(parsed.Domain)
            && parsed.Address.Equals(text.Trim(), StringComparison.Ordinal))
        {
            return new(name, parsed.Address);
        }

        throw new ComposeException(ComposeError.InvalidAddress, field);
    }

    public static IEnumerable<MailboxAddress> Addresses(IEnumerable<OutgoingAddress> addresses, string field) =>
        addresses.Select(address => Address(address, field));

    /// <summary>Reads a Message-ID with or without angle brackets.</summary>
    public static string? MessageId(string? value)
    {
        var id = value?.Trim() ?? "";
        id = id.StartsWith('<') && id.EndsWith('>') ? id[1..^1] : id;
        var at = id.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < id.Length - 1 && id.Length <= 900 && id.All(c => c is > ' ' and < '\x7f' and not ('<' or '>'))
            ? id : null;
    }

    /// <summary>A long chain keeps its first message and the latest ones (RFC 5322, 3.6.4).</summary>
    public static IEnumerable<string> References(IEnumerable<string> values)
    {
        var ids = values.Select(MessageId).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        return ids.Length <= MaxReferences ? ids : [ids[0], .. ids[^(MaxReferences - 1)..]];
    }

    private static bool IsDomain(string domain)
    {
        try
        {
            return domain.Length > 0 && (domain.StartsWith('[')
                || new IdnMapping { UseStd3AsciiRules = true }.GetAscii(domain).Length <= 253);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsForbidden(char c) => char.IsControl(c) || c is '\u2028' or '\u2029';
}
