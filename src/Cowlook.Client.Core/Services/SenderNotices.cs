using System.Text.RegularExpressions;
using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>What somebody should know about the sender of a message before they believe it (architecture/10, section 4.6).</summary>
public static partial class SenderNotices
{
    /// <summary>Where an answer goes, if that is another domain than the one of the sender.</summary>
    public static string? FindReplyTo(MessageDetail detail) => detail.Summary.From is not { } from ? null
        : detail.ReplyTo.Select(person => person.Address).FirstOrDefault(address => !DomainOf(address).Equals(DomainOf(from.Address), StringComparison.OrdinalIgnoreCase));

    /// <summary>An address in the name of the sender that is not the real one. Many programs show the name only.</summary>
    public static string? FindNamedAddress(MailAddress sender) => sender.Name is not { } name ? null
        : AddressPattern().Matches(name).Select(match => match.Value).FirstOrDefault(address => !address.Equals(sender.Address, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether somebody writes from none of the domains of the own server. False as long as nobody knows these.</summary>
    public static bool IsExternal(MailAddress sender, SenderOptions options) =>
        options.Domains.Count != 0 && !options.Domains.Contains(DomainOf(sender.Address), StringComparer.OrdinalIgnoreCase);

    private static string DomainOf(string address) => address[(address.LastIndexOf('@') + 1)..];

    [GeneratedRegex(@"[^\s<>""'(),;:@]+@[^\s<>""'(),;:@]+\.[^\s<>""'(),;:@.]+")]
    private static partial Regex AddressPattern();
}
