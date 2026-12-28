using Cowlook.Contracts;

namespace Cowlook.Client.Core.Services;

/// <summary>
/// What a link of the kind <c>mailto:</c> wants to write (RFC 6068). It only fills in the form: whoever made the link cannot send anything,
/// and a file it names is ignored, because it would come from the computer of the person.
/// </summary>
public sealed record MailLink(IReadOnlyList<MailAddress> To, IReadOnlyList<MailAddress> Cc, IReadOnlyList<MailAddress> Bcc, string? Subject, string? Text)
{
    private const string Scheme = "mailto:";

    /// <summary>The server takes no more of these in the seed of a draft.</summary>
    private const int MostPeople = 100, MostSubject = 998, MostText = 4000;

    /// <returns>Null for something that is no such link.</returns>
    public static MailLink? Parse(string? link)
    {
        if (link?.Trim() is not { } text || !text.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var parts = text[Scheme.Length..].Split('?', 2);
        List<MailAddress> to = [.. Read(parts[0])], cc = [], bcc = [];
        string? subject = null, body = null;
        foreach (var field in parts.Length == 1 ? [] : parts[1].Replace("&amp;", "&", StringComparison.OrdinalIgnoreCase).Split('&'))
        {
            var (name, value) = field.Split('=', 2) is [var left, var right] ? (Decode(left).Trim().ToLowerInvariant(), right) : ("", "");
            switch (name)
            {
                case "to":
                    to.AddRange(Read(value));
                    break;
                case "cc":
                    cc.AddRange(Read(value));
                    break;
                case "bcc":
                    bcc.AddRange(Read(value));
                    break;
                case "subject":
                    subject ??= Cut(string.Join(' ', Decode(value).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)), MostSubject);
                    break;
                case "body":
                    body = Cut(body is null ? Decode(value) : $"{body}\n{Decode(value)}", MostText);
                    break;
            }
        }

        return new([.. to.Take(MostPeople)], [.. cc.Take(MostPeople)], [.. bcc.Take(MostPeople)], subject, body);
    }

    /// <summary>Several addresses stand between commas. A comma that belongs to a name is encoded, so it is decoded afterwards.</summary>
    private static IEnumerable<MailAddress> Read(string text) => text.Split(',').SelectMany(part => RecipientParser.Parse(Decode(part))).Where(person => RecipientParser.IsAddress(person.Address));

    /// <summary>A plus sign is one, and no space as in a form.</summary>
    private static string Decode(string text) => Uri.UnescapeDataString(text);

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
}
