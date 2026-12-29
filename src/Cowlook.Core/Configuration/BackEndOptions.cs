namespace Cowlook.Core.Configuration;

/// <summary>A mail server this installation works with.</summary>
/// <param name="Id">Permanent. Accounts refer to it, and it is part of the OAuth2 redirect address.</param>
/// <param name="Hostname">Base of all endpoints, and the name the certificate must carry.</param>
/// <param name="AllowedUsers">Addresses and domains that may use cowlook, or null for every mailbox.</param>
/// <param name="TrustAnchorFile">Additional root certificates (PEM), or null.</param>
public sealed record BackEndOptions(
    string Id,
    string Type,
    string DisplayName,
    string Hostname,
    Uri WebUrl,
    IReadOnlyList<string>? AllowedUsers,
    string? TrustAnchorFile,
    MailcowOptions Mailcow,
    ImapOptions Imap,
    EndpointOptions Smtp,
    IdentityOptions Identities,
    FilterOptions Filters)
{
    /// <summary>False for the mail server of the development environment and for servers of added accounts.</summary>
    public bool IsMailcow => Type == "mailcow";

    /// <summary>Nobody signs in to cowlook with it. People add accounts of it to theirs.</summary>
    public bool IsLinkable { get; init; }

    /// <summary>
    /// Calendars, tasks and address books. Without a word about it, those of the SOGo that comes with mailcow. Null for a server of added
    /// accounts that has mail only.
    /// </summary>
    public DavEndpointOptions? Dav { get; init; } = new(new($"https://{Hostname}/SOGo/dav/"), IsSogo: true, MaxConcurrentRequests: 4);
}
