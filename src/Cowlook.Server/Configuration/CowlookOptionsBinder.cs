using System.Data.Common;
using System.Text.RegularExpressions;
using Cowlook.Core.Branding;
using Cowlook.Core.Configuration;
using Cowlook.Core.Sessions;
using Cowlook.Server.Services;

namespace Cowlook.Server.Configuration;

/// <summary>
/// Every key of the build with its type, default and rule (architecture/12, section 4). The result is complete even if
/// something is wrong, so that all findings of one run come together.
/// </summary>
internal sealed partial class CowlookOptionsBinder(
    IConfigurationRoot configuration, ConfigurationReader reader, string rootDirectory, bool isDevelopment)
{
    private static readonly Uri Placeholder = new("https://cowlook.invalid/");

    /// <summary>Every page names them all in its rules for the browser.</summary>
    private const int MostAddresses = 20;
    private static readonly TimeSpan Year = TimeSpan.FromDays(365);

    private readonly List<string> _skippedSections = [];

    public CowlookOptions Bind()
    {
        var hosting = ReadHosting();
        var (own, linkable) = ReadBackEnds(hosting.PublicUrl.Host);
        var branding = $"{rootDirectory}/config/branding";
        var options = new CowlookOptions(
            hosting,
            ReadSession(),
            new BrokerOptions(
                ForDevelopment("Cowlook:Broker:Address", key => reader.Url(key, new("http://cowlook-broker:8081")))
                    ?? new("http://cowlook-broker:8081"),
                reader.Secret("Cowlook:Broker:TokenFile", $"{rootDirectory}/secrets/broker.token")!),
            own,
            ReadStorage(),
            ReadKeyRing(),
            ReadRetention(),
            new ContentOptions(
                reader.Boolean("Cowlook:Rendering:TextOnly", false),
                reader.Boolean("Cowlook:RemoteContent:Enabled", true),
                reader.List("Cowlook:Outbound:AdditionalDeniedNetworks", ConfigurationReader.ParseNetwork) ?? [],
                reader.List("Cowlook:Outbound:AllowedCalendarNetworks", ConfigurationReader.ParseNetwork) ?? []),
            new UiOptions(
                reader.Text("Cowlook:Ui:ProductName", "cowlook", maxLength: 64)!,
                reader.Url("Cowlook:Ui:HelpUrl", fallback: null),
                reader.Choice("Cowlook:Ui:DefaultCulture", "en", [.. UiOptions.ShippedCultures]),
                reader.Url("Cowlook:Ui:MeetingUrl", fallback: null))
            {
                SupportUrl = reader.Value("Cowlook:Ui:SupportUrl", (Uri?)null, null, ConfigurationReader.ParseSupportAddress),
                Brand = reader.Value("Cowlook:Ui:BrandColor", (BrandPalette?)null, null, text =>
                    BrandPalette.TryCreate(text) is { } brand ? (brand, null) : ((BrandPalette?)null, "must be a colour as #rrggbb, for example #1262b0")),
                BrandingDirectory = reader.FilePath(BrandLogo.Key, Directory.Exists(branding) ? branding : null)
            },
            new SecurityOptions(
                ForDevelopment("Cowlook:Security:AllowInsecureCookies", key => reader.Boolean(key, false)),
                ForDevelopment("Cowlook:Security:Csp:ReportOnly", key => reader.Boolean(key, false))),
            new DiagnosticsOptions(
                reader.List("Cowlook:Diagnostics:ProtocolTrace:Accounts", ConfigurationReader.ParseAddress, maximum: 5) ?? []),
            new UpdateOptions(
                reader.Boolean("Cowlook:Updates:Check", true),
                reader.Image("Cowlook:Updates:Image", BuildInfo.Image)),
            new NotificationOptions(reader.Boolean("Cowlook:Notifications:Push", true)),
            new PublishingOptions(reader.Boolean("Cowlook:Publishing:Calendars", false), reader.Boolean("Cowlook:Publishing:Keys", false)))
        {
            LinkableServers = linkable
        };
        UnknownKeys.Report(configuration, reader, _skippedSections);
        return options;
    }

    private HostingOptions ReadHosting()
    {
        const string key = "Cowlook:Hosting:PublicUrl", others = "Cowlook:Hosting:AdditionalUrls";
        var url = reader.Url(key, fallback: null, isRequired: true);
        if (url is not null && !CheckAddress(key, url))
        {
            url = Placeholder;
        }

        var additional = new List<Uri>();
        foreach (var (index, other) in (reader.List(others, ConfigurationReader.ParseWebAddress, MostAddresses) ?? []).Index())
        {
            if (!CheckAddress($"{others}:{index}", other, others))
            {
                continue;
            }

            if (additional.Prepend(url).OfType<Uri>().Any(known => known.Authority == other.Authority))
            {
                reader.Report("CFG204", $"{others}:{index}", "is there twice");
                continue;
            }

            additional.Add(other);
        }

        const string proxies = "Cowlook:Hosting:TrustedProxies";
        var trusted = reader.List(proxies, ConfigurationReader.ParseNetwork) ?? [];
        if (trusted.Count == 0 && !isDevelopment)
        {
            reader.Warn("CFG433", proxies, "empty; every client will have the address of the proxy, and all share one sign-in limit");
        }

        return new(url ?? Placeholder, trusted, reader.Size("Cowlook:Hosting:MaxUploadSize", "128MiB", "1MiB", "1GiB")) { AdditionalUrls = additional };
    }

    /// <returns>False for an address nobody can be served at.</returns>
    private bool CheckAddress(string key, Uri url, string? list = null)
    {
        if (url.UserInfo.Length != 0)
        {
            reader.Conceal(list ?? key);
        }

        if (url.AbsolutePath != "/" || url.Query.Length != 0 || url.Fragment.Length != 0 || url.UserInfo.Length != 0)
        {
            reader.Report("CFG204", key, "must consist of scheme, host and port only");
            return false;
        }

        if (url.Scheme != Uri.UriSchemeHttps && !isDevelopment)
        {
            reader.Report("CFG321", key, "must use https");
        }

        return true;
    }

    private SessionPolicy ReadSession()
    {
        var (shortest, longest) = (TimeSpan.FromMinutes(5), TimeSpan.FromDays(30));
        var policy = new SessionPolicy(
            reader.Duration("Cowlook:Session:IdleTimeout", TimeSpan.FromDays(7), shortest, longest),
            reader.Duration("Cowlook:Session:AbsoluteTimeout", TimeSpan.FromDays(30), shortest, longest));
        if (policy.IdleTimeout > policy.AbsoluteTimeout)
        {
            reader.Report("CFG340", "Cowlook:Session:IdleTimeout", "must not exceed Cowlook:Session:AbsoluteTimeout",
                relatedKey: "Cowlook:Session:AbsoluteTimeout");
        }

        return policy;
    }

    private StorageOptions ReadStorage()
    {
        const string key = "Cowlook:Storage:Database:ConnectionString";
        var connectionString = reader.Text(key, "Host=cowlook-db;Database=cowlook;Username=cowlook", maxLength: 1024)!;
        var parts = new DbConnectionStringBuilder();
        try
        {
            parts.ConnectionString = connectionString;
            if (parts.ContainsKey("Password") || parts.ContainsKey("Pwd"))
            {
                reader.ReportLiteralSecret(key, reader.SourceOf(key) ?? "", "use Cowlook:Storage:Database:PasswordFile");
            }

            if (!parts.ContainsKey("Host"))
            {
                reader.Report("CFG203", key, "must name a Host");
            }
        }
        catch (ArgumentException)
        {
            reader.Report("CFG202", key, "is not a connection string");
        }

        return new(rootDirectory, connectionString,
            reader.Secret("Cowlook:Storage:Database:PasswordFile", $"{rootDirectory}/secrets/db.password")!,
            reader.Size("Cowlook:Storage:Blobs:QuotaTotal", "20GiB", "256MiB", "1048576GiB"),
            reader.Size("Cowlook:Storage:MinFreeSpace", "10GiB", "1GiB", "1024GiB"));
    }

    private KeyRingOptions ReadKeyRing()
    {
        const string key = "Cowlook:DataProtection:CertificateFile";
        var certificate = reader.FilePath(key, fallback: null);
        var password = reader.Secret("Cowlook:DataProtection:CertificatePasswordFile", fallback: null);
        if (certificate is null && password is not null)
        {
            reader.Report("CFG203", key, "is required together with Cowlook:DataProtection:CertificatePasswordFile");
        }

        return new($"{rootDirectory}/keys", certificate is null ? null : new(key, certificate), password);
    }

    private RetentionOptions ReadRetention()
    {
        const string bodies = "Cowlook:Retention:BodyIdleExpiry";
        var retention = new RetentionOptions(
            reader.Duration(bodies, TimeSpan.FromDays(14), TimeSpan.FromHours(1), 10 * Year),
            reader.Duration("Cowlook:Retention:AccountPurgeAfter", TimeSpan.FromDays(30), TimeSpan.FromDays(1), 10 * Year),
            reader.Duration("Cowlook:Retention:AuditLogAge", TimeSpan.FromDays(180), TimeSpan.FromDays(30), 10 * Year));
        if (retention.BodyIdleExpiry > retention.AccountPurgeAfter)
        {
            reader.Report("CFG340", bodies, "must not exceed Cowlook:Retention:AccountPurgeAfter",
                relatedKey: "Cowlook:Retention:AccountPurgeAfter");
        }

        return retention;
    }

    /// <summary>The one people sign in to, and those they may add accounts of.</summary>
    private (BackEndOptions? Own, IReadOnlyList<BackEndOptions> Linkable) ReadBackEnds(string publicHost)
    {
        const string section = "Cowlook:BackEnds";

        // All of them are read, so that every mistake is reported.
        var servers = configuration.GetSection(section).GetChildren().Select(child => child.Key).Select(id => (Id: id, Options: ReadBackEnd($"{section}:{id}", id, publicHost))).ToArray();
        var others = servers.Where(server => server.Options is not { IsLinkable: true }).ToArray();
        if (others.Length == 0 && !isDevelopment)
        {
            reader.Report("CFG300", section, "one back end to sign in with is required");
        }
        else if (others.Length > 1)
        {
            reader.Report("CFG300", section, "this release works with one back end to sign in with; others need type \"imap\" and Linkable");
        }

        // The mail server of scripts/dev-services.sh.
        var own = others.Length == 0 && isDevelopment ? ReadPlainBackEnd($"{section}:development", "development", imapPort: 1143, smtpPort: 3025, sievePort: 14190)
            : others.Select(server => server.Options).FirstOrDefault();
        return (own, [.. servers.Select(server => server.Options).OfType<BackEndOptions>().Where(server => server.IsLinkable)]);
    }

    private BackEndOptions? ReadBackEnd(string section, string id, string publicHost)
    {
        if (!BackEndIdPattern().IsMatch(id) || id.Contains("__", StringComparison.Ordinal))
        {
            reader.Report("CFG301", section, "an id starts with a-z and continues with up to 31 of a-z, 0-9 and single _");
        }

        var type = reader.Text($"{section}:Type", fallback: null, isRequired: true);
        if (type == "imap" && reader.Boolean($"{section}:Linkable", false))
        {
            return ReadLinkableBackEnd(section, id);
        }

        if (type == "outlook")
        {
            return ReadOutlook(section, id);
        }

        if (type == "imap" && isDevelopment)
        {
            return ReadPlainBackEnd(section, id, imapPort: 143, smtpPort: 25, sievePort: 4190);
        }

        if (type is not (null or "mailcow"))
        {
            var release = type switch { "imap" => "R2", "graph" => "R3", _ => null };
            reader.Report(release is null ? "CFG204" : "CFG302", $"{section}:Type",
                release is null ? "must be mailcow, imap or outlook" : type == "graph" ? "accounts of Outlook.com have the type \"outlook\"; Microsoft 365 needs release R3" : type == "imap" ? "signing in with a back end of type \"imap\" needs release R2; with Linkable people can add accounts of it"
                    : $"back-end type \"{type}\" needs release {release}");

            // Its other keys follow the rules of that type, which this build does not know.
            _skippedSections.Add($"{section}:");
            return null;
        }

        var hostname = reader.Host($"{section}:Hostname", fallback: null, isRequired: true, allowAddress: false) ?? Placeholder.Host;
        var webUrl = reader.Url($"{section}:WebUrl", new Uri($"https://{hostname}/"))!;
        if (webUrl.Scheme != Uri.UriSchemeHttps || !webUrl.AbsolutePath.EndsWith('/') || webUrl.Query.Length != 0 || webUrl.UserInfo.Length != 0)
        {
            reader.Report("CFG204", $"{section}:WebUrl", "must be an https address that ends with /");
            webUrl = new($"https://{hostname}/"); // what follows from it is no mistake of its own
        }

        var web = ReadDetour($"{section}:Web", webUrl);
        return new(id, "mailcow",
            reader.Text($"{section}:DisplayName", id, maxLength: 64)!,
            hostname,
            webUrl,
            reader.List($"{section}:AllowedUsers", ConfigurationReader.ParseAddressOrDomain, allowEmpty: false),
            reader.FilePath($"{section}:Tls:TrustAnchorFile", fallback: null),
            new MailcowOptions(
                reader.Text($"{section}:OAuth2:ClientId", fallback: null, isRequired: true) ?? "",
                reader.Secret($"{section}:OAuth2:ClientSecretFile", $"{rootDirectory}/secrets/mailcow-oauth.secret")!,
                reader.Secret($"{section}:MailcowApi:KeyFile", $"{rootDirectory}/secrets/mailcow-api.key")!,
                reader.Value($"{section}:Credentials:AppPassword:InstanceLabel", publicHost, publicHost, text =>
                    LabelPattern().IsMatch(text) ? (text, null) : (null, "must consist of letters, digits, dots and hyphens"), "CFG204")!)
            {
                ShowsQuarantine = reader.Boolean($"{section}:Quarantine:Enabled", false),
                OffersTemporaryAddresses = reader.Boolean($"{section}:TemporaryAddresses:Enabled", false),
                OffersSpamFilter = reader.Boolean($"{section}:SpamFilter:Enabled", false)
            },
            new ImapOptions(ReadEndpoint($"{section}:Imap", hostname, 993), reader.Integer($"{section}:Imap:MaxConnections", 400, 1, 100_000)),
            ReadEndpoint($"{section}:Smtp", hostname, 465),
            new IdentityOptions(
                reader.Boolean($"{section}:Identities:AllowFreeFormFrom", true),
                reader.Choice($"{section}:Identities:WhenServerDoesNotEnforce", "Refuse", "Refuse", "Allow") == "Allow",
                reader.Boolean($"{section}:Identities:SenderHeader", false)),
            ReadFilters(section, hostname, 4190, TransportSecurity.StartTls))
        {
            Web = web, Dav = ReadDav(section, new(webUrl, "SOGo/dav/"), isSogo: true, web is null ? null : (webUrl, web))
        };
    }

    /// <summary>Where a web server is for cowlook, if browsers find it elsewhere: another host, another port, or both.</summary>
    /// <returns>Null if nobody says so.</returns>
    private EndpointOptions? ReadDetour(string section, Uri address)
    {
        var (host, serverName) = (reader.Host($"{section}:Host", fallback: null), reader.Host($"{section}:ServerName", fallback: null, allowAddress: false));
        var port = reader.Integer($"{section}:Port", address.Port, 1, 65535);
        return host is null && serverName is null && port == address.Port ? null : new(host ?? address.Host, port) { ServerName = serverName };
    }

    /// <summary>A mail server of somebody else. People add accounts of it to theirs (WP-504).</summary>
    private BackEndOptions ReadLinkableBackEnd(string section, string id)
    {
        var hostname = reader.Host($"{section}:Hostname", fallback: null);
        if (hostname is null && (reader.Find($"{section}:Imap:Host") is null || reader.Find($"{section}:Smtp:Host") is null))
        {
            reader.Report("CFG203", $"{section}:Hostname", "is required unless Imap:Host and Smtp:Host are there");
        }

        // Whoever names both hosts needs no third.
        hostname ??= reader.Find($"{section}:Imap:Host")?.Value ?? Placeholder.Host;
        string[] choices = isDevelopment ? ["Tls", "StartTls", "None"] : ["Tls", "StartTls"];
        var imap = ReadForeignEndpoint($"{section}:Imap", hostname, "Tls", [.. choices.Where(choice => choice != "StartTls")], _ => 993);
        var smtp = ReadForeignEndpoint($"{section}:Smtp", hostname, "StartTls", choices, security => security == TransportSecurity.Tls ? 465 : 587);
        var sieve = reader.Find($"{section}:Sieve:Host") is null ? null : ReadForeignEndpoint($"{section}:Sieve", hostname, "StartTls", [.. choices.Where(choice => choice != "Tls")], _ => 4190);
        return new(id, "imap", reader.Text($"{section}:DisplayName", id, maxLength: 64)!, hostname, new Uri($"https://{hostname}/"),
            AllowedUsers: null, reader.FilePath($"{section}:Tls:TrustAnchorFile", fallback: null), new("", new("", ""), new("", ""), id),
            new(imap, MaxConnections: 0), smtp,
            new IdentityOptions(
                reader.Boolean($"{section}:Identities:AllowFreeFormFrom", true),
                reader.Choice($"{section}:Identities:WhenServerDoesNotEnforce", "Refuse", "Refuse", "Allow") == "Allow",
                reader.Boolean($"{section}:Identities:SenderHeader", false)),
            new(sieve, reader.List($"{section}:Rules:AllowedRedirectDomains", ConfigurationReader.ParseDomain)))
        {
            IsLinkable = true, Dav = ReadForeignDav(section)
        };
    }

    /// <summary>
    /// Outlook.com, Hotmail and Live (architecture/13). Its addresses are those Microsoft names; they can be set in case they change. The
    /// operator has registered cowlook there, and people agree in the browser.
    /// </summary>
    private BackEndOptions ReadOutlook(string section, string id)
    {
        reader.Boolean($"{section}:Linkable", true);
        var wanted = new GraphOptions(ReadService($"{section}:Graph:BaseUrl", "https://graph.microsoft.com/v1.0/"),
            reader.Boolean($"{section}:Graph:Calendars", true), reader.Boolean($"{section}:Graph:Contacts", true), reader.Boolean($"{section}:Graph:Tasks", true));
        string[] scopes = [.. new[] { (wanted.Calendars, "Calendars"), (wanted.Contacts, "Contacts"), (wanted.Tasks, "Tasks") }.Where(part => part.Item1).Select(part => $"https://graph.microsoft.com/{part.Item2}.ReadWrite")];
        var graph = scopes.Length == 0 ? null : wanted;
        string[] choices = isDevelopment ? ["Tls", "StartTls", "None"] : ["Tls", "StartTls"];
        var imap = ReadForeignEndpoint($"{section}:Imap", "outlook.office365.com", "Tls", [.. choices.Where(choice => choice != "StartTls")], _ => 993);
        var smtp = ReadForeignEndpoint($"{section}:Smtp", "smtp-mail.outlook.com", "StartTls", choices, security => security == TransportSecurity.Tls ? 465 : 587);
        return new(id, "outlook", reader.Text($"{section}:DisplayName", "Outlook.com", maxLength: 64)!, imap.Host, new Uri("https://outlook.live.com/"),
            AllowedUsers: null, reader.FilePath($"{section}:Tls:TrustAnchorFile", fallback: null), new("", new("", ""), new("", ""), id), new(imap, MaxConnections: 0), smtp,

            // It takes any sender and refuses only the finished message, so nothing but the own address is offered.
            new IdentityOptions(AllowFreeFormFrom: false, AllowUnenforcedSenders: false, AddSenderHeader: false),
            new(null, reader.List($"{section}:Rules:AllowedRedirectDomains", ConfigurationReader.ParseDomain)))
        {
            IsLinkable = true, Dav = null, Graph = graph, SavesSentCopies = true,
            OAuth = new(reader.Text($"{section}:OAuth2:ClientId", fallback: null, isRequired: true) ?? "", reader.Secret($"{section}:OAuth2:ClientSecretFile", $"{rootDirectory}/secrets/{id}-oauth.secret")!,
                ReadService($"{section}:OAuth2:Authority", "https://login.microsoftonline.com/consumers/oauth2/v2.0/"),
                "https://outlook.office.com/IMAP.AccessAsUser.All https://outlook.office.com/SMTP.Send", graph is null ? null : string.Join(' ', scopes))
        };
    }

    /// <summary>A service that gets tokens, so only the own machine may do without TLS.</summary>
    private Uri ReadService(string key, string usual)
    {
        var url = reader.Url(key, new(usual))!;
        if ((url.Scheme == Uri.UriSchemeHttps || (isDevelopment && url.IsLoopback)) && url.AbsolutePath.EndsWith('/') && url.Query.Length == 0 && url.Fragment.Length == 0 && url.UserInfo.Length == 0)
        {
            return url;
        }

        reader.Report("CFG204", key, "must be an https address that ends with /");
        return new(usual);
    }

    private EndpointOptions ReadForeignEndpoint(string section, string hostname, string security, string[] choices, Func<TransportSecurity, int> portOf)
    {
        var chosen = Enum.Parse<TransportSecurity>(reader.Choice($"{section}:Security", security, choices));
        var host = reader.Host($"{section}:Host", hostname)!;
        return new(host, reader.Integer($"{section}:Port", portOf(chosen), 1, 65535)) { Security = chosen, ServerName = reader.Host($"{section}:ServerName", host, allowAddress: false) ?? host };
    }

    /// <summary>A mail server without TLS and without mailcow, for Development only (WP-108).</summary>
    private BackEndOptions ReadPlainBackEnd(string section, string id, int imapPort, int smtpPort, int sievePort)
    {
        var hostname = reader.Host($"{section}:Hostname", "localhost")!;
        return new(id, "imap", reader.Text($"{section}:DisplayName", id, maxLength: 64)!, hostname, new Uri($"http://{hostname}/"),
            AllowedUsers: null, TrustAnchorFile: null, new("", new("", ""), new("", ""), id)
            {
                ShowsQuarantine = reader.Boolean($"{section}:Quarantine:Enabled", true),
                OffersTemporaryAddresses = reader.Boolean($"{section}:TemporaryAddresses:Enabled", true),
                OffersSpamFilter = reader.Boolean($"{section}:SpamFilter:Enabled", true)
            },
            new(ReadEndpoint($"{section}:Imap", hostname, imapPort, TransportSecurity.None), reader.Integer($"{section}:Imap:MaxConnections", 400, 1, 100_000)),
            ReadEndpoint($"{section}:Smtp", hostname, smtpPort, TransportSecurity.None),
            new(AllowFreeFormFrom: true, AllowUnenforcedSenders: false, AddSenderHeader: false),
            ReadFilters(section, hostname, sievePort, TransportSecurity.None))
        {
            Dav = ReadDav(section, new($"http://{hostname}:5232/"), isSogo: false)
        };
    }

    /// <summary>Not every mail server has calendars, so their address has to be named. SOGo is known by its path, and everything else follows the standards.</summary>
    private DavEndpointOptions? ReadForeignDav(string section)
    {
        if (reader.Find($"{section}:Dav:BaseUrl") is null)
        {
            return null;
        }

        var dav = ReadDav(section, new($"https://{Placeholder.Host}/"), isSogo: false);
        return dav with { IsSogo = dav.BaseUrl.AbsolutePath.EndsWith("/SOGo/dav/", StringComparison.OrdinalIgnoreCase) };
    }

    /// <param name="web">Another web server that is not where its address leads. Calendars at the same address are there as well.</param>
    private DavEndpointOptions ReadDav(string section, Uri fallback, bool isSogo, (Uri Address, EndpointOptions Place)? web = null)
    {
        var key = $"{section}:Dav:BaseUrl";
        var url = reader.Url(key, fallback) ?? fallback;
        if (url.UserInfo.Length != 0)
        {
            reader.Conceal(key);
        }

        // Every request carries the app password, so only the own machine may do without TLS.
        if (!(url.Scheme == Uri.UriSchemeHttps || url.IsLoopback) || !url.AbsolutePath.EndsWith('/') || url.Query.Length != 0 || url.Fragment.Length != 0 || url.UserInfo.Length != 0)
        {
            reader.Report("CFG204", key, "must be an https address that ends with /");
            url = fallback;
        }

        return new(url, isSogo, reader.Integer($"{section}:Dav:MaxConcurrentRequests", 4, 1, 20))
        {
            Endpoint = ReadDetour($"{section}:Dav", url) ?? (web is { } other && other.Address.Authority == url.Authority ? other.Place : null)
        };
    }

    private FilterOptions ReadFilters(string section, string hostname, int port, TransportSecurity security) => new(
        ReadEndpoint($"{section}:Sieve", hostname, port, security),
        reader.List($"{section}:Rules:AllowedRedirectDomains", ConfigurationReader.ParseDomain));

    private EndpointOptions ReadEndpoint(string section, string hostname, int port, TransportSecurity security = TransportSecurity.Tls) =>
        new(reader.Host($"{section}:Host", hostname)!, reader.Integer($"{section}:Port", port, 1, 65535)) { Security = security, ServerName = reader.Host($"{section}:ServerName", fallback: null, allowAddress: false) };

    /// <summary>Reads a key that must not exist anywhere else, because it weakens a protection.</summary>
    private T? ForDevelopment<T>(string key, Func<string, T> read)
    {
        if (isDevelopment)
        {
            return read(key);
        }

        if (reader.Find(key) is not null)
        {
            reader.Report("CFG330", key, "is allowed in the Development environment only");
            _skippedSections.Add(key);
        }

        return default;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,31}$")]
    private static partial Regex BackEndIdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9.-]{1,64}$")]
    private static partial Regex LabelPattern();
}
