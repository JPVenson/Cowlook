using Cowlook.Contracts;

namespace Cowlook.Server.Services.Mail;

/// <summary>What the header of a message says about leaving a list (RFC 2369, RFC 8058) and about its sender (RFC 8601).</summary>
internal static class ListHeaders
{
    private const int MaxLength = 2000;

    public static UnsubscribeOption? ReadUnsubscribe(IReadOnlyDictionary<string, string> headers)
    {
        var targets = ReadTargets(headers);
        if (FindOneClick(headers) is not null)
        {
            return new("oneClick");
        }

        if (targets.FirstOrDefault(target => target.Scheme == Uri.UriSchemeMailto) is { } mail)
        {
            var address = Uri.UnescapeDataString(mail.AbsoluteUri[(mail.Scheme.Length + 1)..].Split('?')[0]);
            var subject = mail.Query.TrimStart('?').Split('&').Select(part => part.Split('=', 2)).FirstOrDefault(part => part.Length == 2 && part[0].Equals("subject", StringComparison.OrdinalIgnoreCase));
            return new("mail", address, subject is null ? "unsubscribe" : Uri.UnescapeDataString(subject[1]));
        }

        return targets.FirstOrDefault(target => target.Scheme == Uri.UriSchemeHttps) is { } page ? new("page", page.AbsoluteUri) : null;
    }

    /// <summary>The address that takes a request without a page, a question or a cookie. Only with the second header is that promised.</summary>
    public static Uri? FindOneClick(IReadOnlyDictionary<string, string> headers) =>
        headers.TryGetValue("List-Unsubscribe-Post", out var post) && post.Trim().Equals("List-Unsubscribe=One-Click", StringComparison.OrdinalIgnoreCase)
            ? ReadTargets(headers).FirstOrDefault(target => target.Scheme == Uri.UriSchemeHttps) : null;

    /// <summary>Only the first of these headers counts, and only if the own mail server has written it. Anybody can write one below.</summary>
    public static bool IsForged(IReadOnlyDictionary<string, string> headers, string ownServer) =>
        headers.TryGetValue("Authentication-Results", out var results) && results.StartsWith(ownServer, StringComparison.OrdinalIgnoreCase)
        && results.Contains("dmarc=fail", StringComparison.OrdinalIgnoreCase);

    /// <summary>What the own mail server has found. As for <see cref="IsForged"/>, nobody else is believed.</summary>
    public static MessageAuthentication? ReadAuthentication(IReadOnlyDictionary<string, string> headers, string ownServer)
    {
        if (!headers.TryGetValue("Authentication-Results", out var results) || !results.StartsWith(ownServer, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string? Find(string method) => results.Split(';').Skip(1).Select(part => part.Trim().Split(' ', 2)[0].Split('=', 2))
            .FirstOrDefault(part => part.Length == 2 && part[0].Equals(method, StringComparison.OrdinalIgnoreCase))?[1].ToLowerInvariant();
        return new(Find("spf"), Find("dkim"), Find("dmarc"));
    }

    private static Uri[] ReadTargets(IReadOnlyDictionary<string, string> headers) => !headers.TryGetValue("List-Unsubscribe", out var value) || value.Length > MaxLength ? []
        : [.. value.Split(',').Select(part => part.Trim().TrimStart('<').TrimEnd('>')).Select(part => Uri.TryCreate(part, UriKind.Absolute, out var target) ? target : null).OfType<Uri>()];
}
