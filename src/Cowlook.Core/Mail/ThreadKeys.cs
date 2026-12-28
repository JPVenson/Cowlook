using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Cowlook.Core.Mail;

/// <summary>
/// How messages find their conversation: by the ids they mention, together with the subject without its prefixes. Somebody who
/// answers an old message under a new subject starts a new conversation.
/// </summary>
public static partial class ThreadKeys
{
    public static IReadOnlyList<Guid> Of(RemoteMessage message)
    {
        var subject = BaseSubject(message.Subject);
        var ids = message.References.Append(message.InReplyTo).Append(message.MessageId).OfType<string>()
            .Select(id => id.Trim().Trim('<', '>')).Where(id => id.Length != 0).Distinct(StringComparer.Ordinal).ToArray();

        // A message nobody can refer to is a conversation of its own.
        return ids.Length == 0 ? [Guid.NewGuid()] : [.. ids.Select(id => Hash($"{id}\n{subject}"))];
    }

    public static string BaseSubject(string? subject)
    {
        var rest = subject?.Trim() ?? "";
        while (Prefix().Match(rest) is { Success: true, Length: > 0 } prefix)
        {
            rest = rest[prefix.Length..].TrimStart();
        }

        return rest.ToUpperInvariant();
    }

    private static Guid Hash(string text) => new(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));

    // Reply and forward in the languages that are common in mail programs, and the tag of a mailing list.
    [GeneratedRegex(@"^((re|aw|antw|sv|vs|ref|r|odp|ynt|fwd?|wg|wtr|tr|vl|vb|doorst|rv|enc|pd|i)(\[\d+\]|\(\d+\))?\s*:|\[[^\]]{1,40}\])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Prefix();
}
