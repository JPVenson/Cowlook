using System.Data.Common;
using System.Text.RegularExpressions;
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
    private static readonly TimeSpan Year = TimeSpan.FromDays(365);

    private readonly List<string> _skippedSections = [];

    public CowlookOptions Bind()
    {
        var hosting = ReadHosting();
        var options = new CowlookOptions(
            hosting,
            ReadSession(),
            new BrokerOptions(
                ForDevelopment("Cowlook:Broker:Address", key => reader.Url(key, new("http://cowlook-broker:8081")))
                    ?? new("http://cowlook-broker:8081"),
                reader.Secret("Cowlook:Broker:TokenFile", $"{rootDirectory}/secrets/broker.token")!),
            ReadBackEnd(hosting.PublicUrl.Host),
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
                reader.Choice("Cowlook:Ui:DefaultCulture", "en", [.. UiOptions.ShippedCultures])),
            new SecurityOptions(
                ForDevelopment("Cowlook:Security:AllowInsecureCookies", key => reader.Boolean(key, false)),
                ForDevelopment("Cowlook:Security:Csp:ReportOnly", key => reader.Boolean(key, false))),
            new DiagnosticsOptions(
                reader.List("Cowlook:Diagnostics:ProtocolTrace:Accounts", ConfigurationReader.ParseAddress, maximum: 5) ?? []),
            new UpdateOptions(
                reader.Boolean("Cowlook:Updates:Check", true),
                reader.Image("Cowlook:Updates:Image", BuildInfo.Image)));
        UnknownKeys.Report(configuration, reader, _skippedSections);
        return options;
    }

    private HostingOptions ReadHosting()
    {
        const string key = "Cowlook:Hosting:PublicUrl";
        var url = reader.Url(key, fallback: null, isRequired: true);
        if (url is not null)
        {
            if (url.UserInfo.Length != 0)
            {
                reader.Conceal(key);
            }

            if (url.AbsolutePath != "/" || url.Query.Length != 0 || url.Fragment.Length != 0 || url.UserInfo.Length != 0)
            {
                reader.Report("CFG204", key, "must consist of scheme, host and port only");
                url = Placeholder;
            }
            else if (url.Scheme != Uri.UriSchemeHttps && !isDevelopment)
            {
                reader.Report("CFG321", key, "must use https");
            }
        }

        const string proxies = "Cowlook:Hosting:TrustedProxies";
        var trusted = reader.List(proxies, ConfigurationReader.ParseNetwork) ?? [];
        if (trusted.Count == 0 && !isDevelopment)
        {
            reader.Warn("CFG433", proxies, "empty; every client will have the address of the proxy, and all share one sign-in limit");
        }

        return new(url ?? Placeholder, trusted, reader.Size("Cowlook:Hosting:MaxUploadSize", "128MiB", "1MiB", "1GiB"));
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

    private BackEndOptions? ReadBackEnd(string publicHost)
    {
        const string section = "Cowlook:BackEnds";
        var ids = configuration.GetSection(section).GetChildren().Select(child => child.Key).ToArray();
        if (ids.Length == 0 && !isDevelopment)
        {
            reader.Report("CFG300", section, "one back end is required");
        }
        else if (ids.Length > 1)
        {
            reader.Report("CFG300", section, "this release works with one back end");
        }

        if (ids.Length == 0 && isDevelopment)
        {
            // The mail server of scripts/dev-services.sh.
            return ReadPlainBackEnd($"{section}:development", "development", imapPort: 1143, smtpPort: 3025, sievePort: 14190);
        }

        // All of them are read, so that every mistake is reported.
        return ids.Select(id => ReadBackEnd($"{section}:{id}", id, publicHost)).ToArray().FirstOrDefault();
    }

    private BackEndOptions? ReadBackEnd(string section, string id, string publicHost)
    {
        if (!BackEndIdPattern().IsMatch(id) || id.Contains("__", StringComparison.Ordinal))
        {
            reader.Report("CFG301", section, "an id starts with a-z and continues with up to 31 of a-z, 0-9 and single _");
        }

        var type = reader.Text($"{section}:Type", fallback: null, isRequired: true);
        if (type == "imap" && isDevelopment)
        {
            return ReadPlainBackEnd(section, id, imapPort: 143, smtpPort: 25, sievePort: 4190);
        }

        if (type is not (null or "mailcow"))
        {
            var release = type switch { "imap" => "R2", "graph" => "R3", _ => null };
            reader.Report(release is null ? "CFG204" : "CFG302", $"{section}:Type",
                release is null ? "must be mailcow" : $"back-end type \"{type}\" needs release {release}");

            // Its other keys follow the rules of that type, which this build does not know.
            _skippedSections.Add($"{section}:");
            return null;
        }

        var hostname = reader.Host($"{section}:Hostname", fallback: null, isRequired: true, allowAddress: false) ?? Placeholder.Host;
        var webUrl = reader.Url($"{section}:WebUrl", new Uri($"https://{hostname}/"))!;
        if (webUrl.Scheme != Uri.UriSchemeHttps || !webUrl.AbsolutePath.EndsWith('/') || webUrl.Query.Length != 0 || webUrl.UserInfo.Length != 0)
        {
            reader.Report("CFG204", $"{section}:WebUrl", "must be an https address that ends with /");
        }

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
                    LabelPattern().IsMatch(text) ? (text, null) : (null, "must consist of letters, digits, dots and hyphens"), "CFG204")!),
            new ImapOptions(ReadEndpoint($"{section}:Imap", hostname, 993), reader.Integer($"{section}:Imap:MaxConnections", 400, 1, 100_000)),
            ReadEndpoint($"{section}:Smtp", hostname, 465),
            new IdentityOptions(
                reader.Boolean($"{section}:Identities:AllowFreeFormFrom", true),
                reader.Choice($"{section}:Identities:WhenServerDoesNotEnforce", "Refuse", "Refuse", "Allow") == "Allow",
                reader.Boolean($"{section}:Identities:SenderHeader", false)),
            ReadFilters(section, hostname, 4190))
        {
            Dav = ReadDav(section, new($"https://{hostname}/SOGo/dav/"), isSogo: true)
        };
    }

    /// <summary>A mail server without TLS and without mailcow, for Development only (WP-108).</summary>
    private BackEndOptions ReadPlainBackEnd(string section, string id, int imapPort, int smtpPort, int sievePort)
    {
        var hostname = reader.Host($"{section}:Hostname", "localhost")!;
        return new(id, "imap", reader.Text($"{section}:DisplayName", id, maxLength: 64)!, hostname, new Uri($"http://{hostname}/"),
            AllowedUsers: null, TrustAnchorFile: null, new("", new("", ""), new("", ""), id),
            new(ReadEndpoint($"{section}:Imap", hostname, imapPort), reader.Integer($"{section}:Imap:MaxConnections", 400, 1, 100_000)),
            ReadEndpoint($"{section}:Smtp", hostname, smtpPort),
            new(AllowFreeFormFrom: true, AllowUnenforcedSenders: false, AddSenderHeader: false),
            ReadFilters(section, hostname, sievePort))
        {
            Dav = ReadDav(section, new($"http://{hostname}:5232/"), isSogo: false)
        };
    }

    private DavEndpointOptions ReadDav(string section, Uri fallback, bool isSogo)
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

        return new(url, isSogo, reader.Integer($"{section}:Dav:MaxConcurrentRequests", 4, 1, 20));
    }

    private FilterOptions ReadFilters(string section, string hostname, int port) => new(
        ReadEndpoint($"{section}:Sieve", hostname, port),
        reader.List($"{section}:Rules:AllowedRedirectDomains", ConfigurationReader.ParseDomain));

    private EndpointOptions ReadEndpoint(string section, string hostname, int port) =>
        new(reader.Host($"{section}:Host", hostname)!, reader.Integer($"{section}:Port", port, 1, 65535));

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
