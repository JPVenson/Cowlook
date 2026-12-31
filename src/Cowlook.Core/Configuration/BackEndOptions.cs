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
    /// <summary>Where the server for <see cref="WebUrl"/> is as seen from here, if that is not where the address leads. Browsers always use the address.</summary>
    public EndpointOptions? Web { get; init; }

    /// <summary>False for the mail server of the development environment and for servers of added accounts.</summary>
    public bool IsMailcow => Type == "mailcow";

    /// <summary>Nobody signs in to cowlook with it. People add accounts of it to theirs.</summary>
    public bool IsLinkable { get; init; }

    /// <summary>People let cowlook in at the provider instead of entering a password. Null for passwords.</summary>
    public OAuthOptions? OAuth { get; init; }

    /// <summary>The server puts everything it sends into the folder for sent mail by itself, so a second copy would be one too many.</summary>
    public bool SavesSentCopies { get; init; }

    /// <summary>Calendars, contacts and tasks at Microsoft Graph. Null everywhere else, and if the operator wants mail only.</summary>
    public GraphOptions? Graph { get; init; }

    /// <summary>Accounts of this server have calendars here.</summary>
    public bool HasCalendars => Dav is not null || Graph is not null;

    /// <summary>
    /// Calendars, tasks and address books. Without a word about it, those of the SOGo that comes with mailcow. Null for a server of added
    /// accounts that has mail only.
    /// </summary>
    public DavEndpointOptions? Dav { get; init; } = new(new($"https://{Hostname}/SOGo/dav/"), IsSogo: true, MaxConcurrentRequests: 4);
}
