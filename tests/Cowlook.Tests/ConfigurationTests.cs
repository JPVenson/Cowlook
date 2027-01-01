using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cowlook.Core.Configuration;
using Cowlook.Core.Mail;
using Cowlook.Server.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace Cowlook.Tests;

public sealed class ConfigurationTests : IDisposable
{
    private readonly ConfigurationCheck _check = new();

    public void Dispose() => _check.Dispose();

    [Fact]
    public void The_documented_example_is_accepted_and_the_rest_are_defaults()
    {
        Assert.True(_check.Run(out var options, arguments: "--strict"), _check.Output);
        Assert.Empty(_check.Findings);
        Assert.Equal("https://webmail.example.org", options.Hosting.Origin);
        Assert.Equal(IPNetwork.Parse("172.30.0.1/32"), Assert.Single(options.Hosting.TrustedProxies));
        Assert.Equal((TimeSpan.FromDays(7), TimeSpan.FromDays(30)), (options.Session.IdleTimeout, options.Session.AbsoluteTimeout));
        var backEnd = options.BackEnd!;
        Assert.Equal(("mailcow", "Example Mail", "https://mail.example.org/"), (backEnd.Id, backEnd.DisplayName, backEnd.WebUrl.AbsoluteUri));
        Assert.Equal(("mail.example.org", 993, 465), (backEnd.Imap.Endpoint.Host, backEnd.Imap.Endpoint.Port, backEnd.Smtp.Port));
        Assert.Equal("webmail.example.org", backEnd.Mailcow.InstanceLabel);
        Assert.Null(backEnd.AllowedUsers);
        Assert.Equal((20L << 30, 10L << 30), (options.Storage.BlobQuota, options.Storage.MinFreeSpace));
        Assert.Contains("redirect address to register: https://webmail.example.org/auth/oauth/mailcow/callback", _check.Output);
    }

    [Theory]
    [InlineData("\"PublicUrl\": \"https://webmail.example.org/\",", "CFG203", "Cowlook:Hosting:PublicUrl")]
    [InlineData("\"Type\": \"mailcow\",", "CFG203", "Cowlook:BackEnds:mailcow:Type")]
    [InlineData("\"Hostname\": \"mail.example.org\",", "CFG203", "Cowlook:BackEnds:mailcow:Hostname")]
    [InlineData("\"ClientId\": \"3f9a1c0b7d2e\"", "CFG203", "Cowlook:BackEnds:mailcow:OAuth2:ClientId")]
    public void Every_required_line_is_missed_by_name(string line, string code, string key)
    {
        Assert.False(_check.Run(out _, Without(line)));
        var error = Assert.Single(_check.Errors);
        Assert.Equal((code, key), (error.Code, error.Key));
    }

    [Theory]
    // Phase 2: keys and types
    [InlineData("""{"Hosting":{"PublicUri":"https://a.example/"}}""", "CFG201", "Cowlook:Hosting:PublicUri")]
    [InlineData("""{"Ui":{"Colour":{"Header":"red","Footer":"blue"}}}""", "CFG201", "Cowlook:Ui:Colour")]
    [InlineData("""{"Hosting":{"PublicUrl":"webmail.example.org"}}""", "CFG202", "Cowlook:Hosting:PublicUrl")]
    [InlineData("""{"Hosting":{"PublicUrl":"mailto:person@example.org"}}""", "CFG202", "Cowlook:Hosting:PublicUrl")]
    [InlineData("""{"Hosting":{"TrustedProxies":["172.30.0.1","gateway"]}}""", "CFG202", "Cowlook:Hosting:TrustedProxies:1")]
    [InlineData("""{"Hosting":{"TrustedProxies":"172.30.0.1"}}""", "CFG202", "Cowlook:Hosting:TrustedProxies")]
    [InlineData("""{"Hosting":{"MaxUploadSize":"128 MB"}}""", "CFG202", "Cowlook:Hosting:MaxUploadSize")]
    [InlineData("""{"Session":{"IdleTimeout":"7 days"}}""", "CFG202", "Cowlook:Session:IdleTimeout")]
    [InlineData("""{"Session":"long"}""", "CFG202", "Cowlook:Session")]
    [InlineData("""{"Rendering":{"TextOnly":"yes"}}""", "CFG202", "Cowlook:Rendering:TextOnly")]
    [InlineData("""{"Updates":{"Check":{"Daily":true}}}""", "CFG202", "Cowlook:Updates:Check")]
    [InlineData("""{"Updates":{"Image":"ghcr.io/owner/cowlook:1.0"}}""", "CFG202", "Cowlook:Updates:Image")]
    [InlineData("""{"Outbound":{"AdditionalDeniedNetworks":["198.51.100.0/33"]}}""", "CFG202", "Cowlook:Outbound:AdditionalDeniedNetworks:0")]
    [InlineData("""{"Ui":{"HelpUrl":"help.html"}}""", "CFG202", "Cowlook:Ui:HelpUrl")]
    [InlineData("""{"Ui":{"SupportUrl":"http://help.example.org/"}}""", "CFG202", "Cowlook:Ui:SupportUrl")]
    [InlineData("""{"Ui":{"SupportUrl":"javascript:alert(1)"}}""", "CFG202", "Cowlook:Ui:SupportUrl")]
    [InlineData("""{"Ui":{"SupportUrl":"mailto:"}}""", "CFG202", "Cowlook:Ui:SupportUrl")]
    [InlineData("""{"Ui":{"BrandColor":"blue"}}""", "CFG202", "Cowlook:Ui:BrandColor")]
    [InlineData("""{"Ui":{"BrandingDirectory":"branding"}}""", "CFG202", "Cowlook:Ui:BrandingDirectory")]
    [InlineData("""{"Ui":{"BrandingDirectory":"/nonexistent"}}""", "CFG423", "Cowlook:Ui:BrandingDirectory")]
    [InlineData("""{"Storage":{"Database":{"ConnectionString":"nonsense"}}}""", "CFG202", "Cowlook:Storage:Database:ConnectionString")]
    [InlineData("""{"Storage":{"Database":{"PasswordFile":"db.password"}}}""", "CFG202", "Cowlook:Storage:Database:PasswordFile")]
    [InlineData("""{"BackEnds":{"mailcow":{"Hostname":"https://mail.example.org"}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Hostname")]
    [InlineData("""{"BackEnds":{"mailcow":{"Hostname":"192.0.2.1"}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Hostname")]
    [InlineData("""{"BackEnds":{"mailcow":{"Hostname":"host-gateway"}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Hostname")]
    [InlineData("""{"BackEnds":{"mailcow":{"AllowedUsers":["anna@example.org","*@example.org"]}}}""", "CFG202", "Cowlook:BackEnds:mailcow:AllowedUsers:1")]
    [InlineData("""{"BackEnds":{"mailcow":{"Imap":{"Port":"imaps"}}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Imap:Port")]
    [InlineData("""{"Diagnostics":{"ProtocolTrace":{"Accounts":["anna"]}}}""", "CFG202", "Cowlook:Diagnostics:ProtocolTrace:Accounts:0")]
    [InlineData("""{"Storage":{"Database":{"ConnectionString":"Database=cowlook"}}}""", "CFG203", "Cowlook:Storage:Database:ConnectionString")]
    // Phase 2: ranges
    [InlineData("""{"Hosting":{"PublicUrl":"https://example.org/mail"}}""", "CFG204", "Cowlook:Hosting:PublicUrl")]
    [InlineData("""{"Hosting":{"AdditionalUrls":["https://post.example.org/","https://example.org/mail"]}}""", "CFG204", "Cowlook:Hosting:AdditionalUrls:1")]
    [InlineData("""{"Hosting":{"AdditionalUrls":["https://post.example.org","https://POST.example.org/"]}}""", "CFG204", "Cowlook:Hosting:AdditionalUrls:1")]
    [InlineData("""{"Hosting":{"AdditionalUrls":["https://webmail.example.org/"]}}""", "CFG204", "Cowlook:Hosting:AdditionalUrls:0")]
    [InlineData("""{"Hosting":{"AdditionalUrls":["https://user:canary-secret@example.org/"]}}""", "CFG204", "Cowlook:Hosting:AdditionalUrls:0")]
    [InlineData("""{"Hosting":{"PublicUrl":"https://user:canary-secret@example.org/"}}""", "CFG204", "Cowlook:Hosting:PublicUrl")]
    [InlineData("""{"Hosting":{"MaxUploadSize":"2GiB"}}""", "CFG204", "Cowlook:Hosting:MaxUploadSize")]
    [InlineData("""{"Session":{"IdleTimeout":"00:04:59"}}""", "CFG204", "Cowlook:Session:IdleTimeout")]
    [InlineData("""{"Session":{"AbsoluteTimeout":"30.00:00:01"}}""", "CFG204", "Cowlook:Session:AbsoluteTimeout")]
    [InlineData("""{"Storage":{"MinFreeSpace":"500MiB"}}""", "CFG204", "Cowlook:Storage:MinFreeSpace")]
    [InlineData("""{"Retention":{"AuditLogAge":"7.00:00:00"}}""", "CFG204", "Cowlook:Retention:AuditLogAge")]
    [InlineData("""{"Ui":{"DefaultCulture":"fr"}}""", "CFG204", "Cowlook:Ui:DefaultCulture")]
    [InlineData("""{"Ui":{"ProductName":""}}""", "CFG204", "Cowlook:Ui:ProductName")]
    [InlineData("""{"BackEnds":{"mailcow":{"Type":"exchange"}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Type")]
    [InlineData("""{"BackEnds":{"mailcow":{"WebUrl":"http://mail.example.org/"}}}""", "CFG204", "Cowlook:BackEnds:mailcow:WebUrl")]
    [InlineData("""{"BackEnds":{"mailcow":{"AllowedUsers":[]}}}""", "CFG204", "Cowlook:BackEnds:mailcow:AllowedUsers")]
    [InlineData("""{"BackEnds":{"mailcow":{"Smtp":{"Port":0}}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Smtp:Port")]
    [InlineData("""{"BackEnds":{"mailcow":{"Web":{"Host":"https://nginx"}}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Web:Host")]
    [InlineData("""{"BackEnds":{"mailcow":{"Imap":{"ServerName":"192.0.2.1"}}}}""", "CFG202", "Cowlook:BackEnds:mailcow:Imap:ServerName")]
    [InlineData("""{"BackEnds":{"mailcow":{"Identities":{"WhenServerDoesNotEnforce":"Maybe"}}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Identities:WhenServerDoesNotEnforce")]
    [InlineData("""{"BackEnds":{"mailcow":{"Credentials":{"AppPassword":{"InstanceLabel":"my label"}}}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Credentials:AppPassword:InstanceLabel")]
    [InlineData("""{"Diagnostics":{"ProtocolTrace":{"Accounts":["a@b.c","b@b.c","c@b.c","d@b.c","e@b.c","f@b.c"]}}}""", "CFG204", "Cowlook:Diagnostics:ProtocolTrace:Accounts")]
    // Phase 3: relations and releases
    [InlineData("""{"BackEnds":{"second":{"Type":"mailcow","Hostname":"b.example","OAuth2":{"ClientId":"x"}}}}""", "CFG300", "Cowlook:BackEnds")]
    [InlineData("""{"Features":{"Rules":false}}""", "CFG302", "Cowlook:Features:Rules")]
    [InlineData("""{"SignIn":{"PassThroughForm":{"Enabled":true}}}""", "CFG302", "Cowlook:SignIn:PassThroughForm:Enabled")]
    [InlineData("""{"BackEnds":{"mailcow":{"Dav":{"BaseUrl":"http://mail.example.org/SOGo/dav/"}}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Dav:BaseUrl")]
    [InlineData("""{"BackEnds":{"mailcow":{"Dav":{"MaxConcurrentRequests":0}}}}""", "CFG204", "Cowlook:BackEnds:mailcow:Dav:MaxConcurrentRequests")]
    [InlineData("""{"BackEnds":{"mailcow":{"Dav":{"Profile":"sogo"}}}}""", "CFG302", "Cowlook:BackEnds:mailcow:Dav:Profile")]
    [InlineData("""{"BackEnds":{"mailcow":{"Type":"imap","Domains":["example.org"]}}}""", "CFG302", "Cowlook:BackEnds:mailcow:Type")]

    [InlineData("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Hostname":"mail.example.net","Imap":{"Security":"None"}}}}""", "CFG204", "Cowlook:BackEnds:other:Imap:Security")]
    [InlineData("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Hostname":"mail.example.net","Smtp":{"Security":"None"}}}}""", "CFG204", "Cowlook:BackEnds:other:Smtp:Security")]
    [InlineData("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Hostname":"mail.example.net","Domains":["example.net"]}}}""", "CFG302", "Cowlook:BackEnds:other:Domains:0")]
    [InlineData("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Hostname":"mail.example.net","Tls":{"TrustAnchorFile":"/nonexistent"}}}}""", "CFG421", "Cowlook:BackEnds:other:Tls:TrustAnchorFile")]
    [InlineData("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Hostname":"mail.example.net","Dav":{"BaseUrl":"http://dav.example.net/"}}}}""", "CFG204", "Cowlook:BackEnds:other:Dav:BaseUrl")]
    [InlineData("""{"BackEnds":{"mailcow":{"Linkable":true}}}""", "CFG302", "Cowlook:BackEnds:mailcow:Linkable")]

    [InlineData("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"id","ClientSecretFile":"/nonexistent"}}}}""", "CFG400", "Cowlook:BackEnds:outlook:OAuth2:ClientSecretFile")]
    [InlineData("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"id","ClientSecretFile":"/etc/hostname","ClientSecret":"canary-secret"}}}}""", "CFG410", "Cowlook:BackEnds:outlook:OAuth2:ClientSecret")]
    [InlineData("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"id","ClientSecretFile":"/etc/hostname","Authority":"http://sign-in.example/"}}}}""", "CFG204", "Cowlook:BackEnds:outlook:OAuth2:Authority")]

    [InlineData("""{"Hosting":{"PublicUrl":"http://webmail.example.org/"}}""", "CFG321", "Cowlook:Hosting:PublicUrl")]
    [InlineData("""{"Hosting":{"AdditionalUrls":["http://post.example.org/"]}}""", "CFG321", "Cowlook:Hosting:AdditionalUrls:0")]
    [InlineData("""{"Security":{"AllowInsecureCookies":true}}""", "CFG330", "Cowlook:Security:AllowInsecureCookies")]
    [InlineData("""{"Broker":{"Address":"http://localhost:8082"}}""", "CFG330", "Cowlook:Broker:Address")]
    [InlineData("""{"Session":{"AbsoluteTimeout":"1.00:00:00"}}""", "CFG340", "Cowlook:Session:IdleTimeout")]
    [InlineData("""{"Retention":{"BodyIdleExpiry":"60.00:00:00"}}""", "CFG340", "Cowlook:Retention:BodyIdleExpiry")]
    // Phase 4: secrets
    [InlineData("""{"Storage":{"Database":{"PasswordFile":"/nonexistent"}}}""", "CFG400", "Cowlook:Storage:Database:PasswordFile")]
    [InlineData("""{"Broker":{"TokenFile":"/nonexistent"}}""", "CFG400", "Cowlook:Broker:TokenFile")]
    [InlineData("""{"Storage":{"Database":{"Password":"canary-secret"}}}""", "CFG410", "Cowlook:Storage:Database:Password")]
    [InlineData("""{"Storage":{"Database":{"ConnectionString":"Host=db;Password=canary-secret"}}}""", "CFG410", "Cowlook:Storage:Database:ConnectionString")]
    [InlineData("""{"Broker":{"Token":"canary-secret"}}""", "CFG410", "Cowlook:Broker:Token")]
    [InlineData("""{"BackEnds":{"mailcow":{"OAuth2":{"ClientSecret":"canary-secret"}}}}""", "CFG410", "Cowlook:BackEnds:mailcow:OAuth2:ClientSecret")]
    [InlineData("""{"BackEnds":{"mailcow":{"MailcowApi":{"Key":"canary-secret"}}}}""", "CFG410", "Cowlook:BackEnds:mailcow:MailcowApi:Key")]
    [InlineData("""{"DataProtection":{"CertificateFile":"/nonexistent"}}""", "CFG421", "Cowlook:DataProtection:CertificateFile")]
    [InlineData("""{"BackEnds":{"mailcow":{"Tls":{"TrustAnchorFile":"/nonexistent"}}}}""", "CFG421", "Cowlook:BackEnds:mailcow:Tls:TrustAnchorFile")]
    public void Every_faulty_example_is_refused_with_key_and_reason(string fault, string code, string key)
    {
        Assert.False(_check.Run(out _, Merge(fault), arguments: "--print"));
        var error = Assert.Single(_check.Errors);
        Assert.Equal((code, key), (error.Code, error.Key));
        Assert.Matches("^cowlook.json:[0-9]+$", error.Source);
        Assert.DoesNotContain("canary", _check.Output);
    }

    [Fact]
    public void All_mistakes_are_reported_in_one_run_with_their_lines()
    {
        Assert.False(_check.Run(out _, """
            {
              "Cowlook": {
                "Hosting": { "PublicUri": "https://webmail.example.org/" },
                "Session": { "IdleTimeout": "soon" },
                "Broker": { "Token": "canary" },
                "BackEnds": {
                  "mailcow": {
                    "Type": "mailcow",
                    "Hostname": "mail.example.org",
                    "Imap": { "Port": 99999 },
                    "Sieve": { "Security": "Tls" }
                  },
                  "Partner": { "Type": "imap" }
                },
                "Ui": { "ProductName": "one" },
                "Ui": { "ProductName": "two" }
              },
              "Kestrel": {}
            }
            """));
        foreach (var expected in new (string, string, string?)[]
        {
            ("E CFG103", "Cowlook:Ui", "cowlook.json:16"),
            ("E CFG201", "Cowlook:Hosting:PublicUri", "cowlook.json:3"),
            ("E CFG202", "Cowlook:Session:IdleTimeout", "cowlook.json:4"),
            ("E CFG203", "Cowlook:Hosting:PublicUrl", null),
            ("E CFG203", "Cowlook:BackEnds:mailcow:OAuth2:ClientId", null),
            ("E CFG204", "Cowlook:BackEnds:mailcow:Imap:Port", "cowlook.json:10"),
            ("E CFG300", "Cowlook:BackEnds", "cowlook.json:6"),
            ("E CFG301", "Cowlook:BackEnds:Partner", "cowlook.json:13"),
            ("E CFG302", "Cowlook:BackEnds:Partner:Type", "cowlook.json:13"),
            ("E CFG302", "Cowlook:BackEnds:mailcow:Sieve:Security", "cowlook.json:11"),
            ("E CFG410", "Cowlook:Broker:Token", "cowlook.json:5"),
            ("W CFG140", "Kestrel", "cowlook.json:18"),
            ("W CFG433", "Cowlook:Hosting:TrustedProxies", null)
        })
        {
            Assert.True(_check.Findings.Contains(expected), $"{expected} is missing in\n{_check.Output}");
        }

        Assert.Equal(13, _check.Findings.Count);
        Assert.Contains("did you mean \"PublicUrl\"?", _check.Output);
        Assert.Contains("Result: 11 errors, 2 warnings. cowlook does not start (exit code 78).", _check.Output);
        Assert.DoesNotContain("canary", _check.Output);
    }

    [Theory]
    [InlineData("""{ "Cowlook": { "Ui": { "ProductName" "x" } } }""", "CFG102", "cowlook.json:1")]
    [InlineData("{\n  \"Cowlook\": {\n    \"Ui\": {\n  }\n}", "CFG102", "cowlook.json:5")]
    [InlineData("[]", "CFG102", "cowlook.json:1")]
    [InlineData("", "CFG102", "cowlook.json:1")]
    public void A_file_that_is_no_json_is_the_only_finding(string file, string code, string source)
    {
        Assert.False(_check.Run(out _, file));
        Assert.Equal((code, _check.File, source), Assert.Single(_check.Findings.Select(finding => (finding.Code[2..], finding.Key, finding.Source))));
    }

    [Fact]
    public void A_named_file_has_to_exist()
    {
        Assert.False(_check.Run(out _, file: null));
        Assert.Equal("CFG100", Assert.Single(_check.Errors).Code);
    }

    [Fact]
    public void An_environment_variable_wins_over_the_file_but_must_not_hold_a_secret()
    {
        using var _ = new Variables(("Cowlook__Ui__ProductName", "Post"), ("Cowlook__Hosting__TrustedProxies__1", "172.30.0.2"));
        Assert.True(_check.Run(out var options, Merge("""{"Ui":{"ProductName":"Mail"}}"""), arguments: "--print"), _check.Output);
        Assert.Equal("Post", options.Ui.ProductName);
        Assert.Contains("Cowlook:Ui:ProductName = Post  [environment variable Cowlook__Ui__ProductName]", _check.Output);
        Assert.Equal(2, options.Hosting.TrustedProxies.Count);
        Assert.Equal("W CFG130", Assert.Single(_check.Findings).Code);

        using var secrets = new Variables(("Cowlook__Broker__Token", "canary"), ("Cowlook__Storage__Database__ConnectionString", "Host=db;Pwd=canary"));
        Assert.False(_check.Run(out options));
        Assert.Equal(["CFG411", "CFG411"], _check.Errors.Select(error => error.Code));
        Assert.DoesNotContain("canary", _check.Output);
    }

    [Fact]
    public void Each_process_needs_its_own_secrets_and_the_server_must_not_see_those_of_the_broker()
    {
        Assert.False(_check.Run(out _, arguments: "--broker"));
        Assert.Equal(["CFG400", "CFG400", "CFG420"], _check.Errors.Select(error => error.Code));

        _check.WriteSecret("mailcow-oauth.secret", "canary-oauth");
        _check.WriteSecret("mailcow-api.key", "canary-api-key");
        Directory.CreateDirectory(Path.Combine(_check.Root, "broker"));
        Assert.True(_check.Run(out _, arguments: ["--broker", "--print"]), _check.Output);
        Assert.DoesNotContain("canary", _check.Output);

        Assert.False(_check.Run(out _));
        Assert.Equal([("CFG412", "Cowlook:BackEnds:mailcow:OAuth2:ClientSecretFile"), ("CFG412", "Cowlook:BackEnds:mailcow:MailcowApi:KeyFile")],
            _check.Errors.Select(error => (error.Code, error.Key)));
    }

    [Fact]
    public void Secrets_are_read_without_the_line_break_of_the_editor_and_a_short_token_is_refused()
    {
        Assert.Equal("two words ", SecretReader.TryRead(new("key", _check.WriteSecret("a", "two words \r\n"))));
        Assert.Equal("x\n", SecretReader.TryRead(new("key", _check.WriteSecret("a", "x\n\n"))));
        Assert.Null(SecretReader.TryRead(new("key", _check.WriteSecret("a", "\n"))));
        Assert.Null(SecretReader.TryRead(new("key", _check.WriteSecret("a", new string('x', 64 * 1024 + 1)))));

        _check.WriteSecret("broker.token", "canary-short");
        Assert.False(_check.Run(out _, arguments: "--print"));
        Assert.Equal("CFG401", Assert.Single(_check.Errors).Code);
        Assert.DoesNotContain("canary", _check.Output);
    }

    [Fact]
    public void The_key_ring_needs_its_directory_and_a_usable_certificate()
    {
        var certificate = Path.Combine(_check.Root, "secrets", "keyring.pfx");
        _check.WriteSecret("keyring.password", "canary-certificate\n");
        var file = Merge($$$"""{"DataProtection":{"CertificateFile":"{{{certificate}}}","CertificatePasswordFile":"{{{_check.Root}}}/secrets/keyring.password"}}""");

        WriteCertificate(days: 3650, "canary-certificate");
        Assert.True(_check.Run(out _, file, arguments: "--strict"), _check.Output);
        WriteCertificate(days: 10, "canary-certificate");
        Assert.True(_check.Run(out _, file));
        Assert.Equal("W CFG422", Assert.Single(_check.Findings).Code);
        Assert.False(_check.Run(out _, file, arguments: "--strict"));
        WriteCertificate(days: 3650, "another password");
        Assert.False(_check.Run(out _, file));
        Assert.Equal("CFG421", Assert.Single(_check.Errors).Code);

        Directory.Delete(Path.Combine(_check.Root, "keys"));
        Assert.False(_check.Run(out _));
        Assert.Equal("CFG420", Assert.Single(_check.Errors).Code);

        // Without it nobody could attach a file or send a message, and that would show only then.
        Directory.CreateDirectory(Path.Combine(_check.Root, "keys"));
        Directory.Delete(Path.Combine(_check.Root, "data"));
        Assert.False(_check.Run(out _));
        Assert.Equal(("CFG420", $"{_check.Root}/data"), (Assert.Single(_check.Errors).Code, _check.Errors.Single().Key));

        void WriteCertificate(int days, string password)
        {
            using var key = RSA.Create(2048);
            var now = DateTimeOffset.UtcNow;
            using var created = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(now.AddDays(-1), now.AddDays(days));
            File.WriteAllBytes(certificate, created.Export(X509ContentType.Pkcs12, password));
        }
    }

    [Fact]
    public void Servers_of_added_accounts_get_the_usual_ports_and_never_a_readable_connection()
    {
        Assert.True(_check.Run(out var options, Merge("""
            {"BackEnds":{
                "other":{"Type":"imap","Linkable":true,"DisplayName":"Other Mail","Hostname":"mail.example.net","Sieve":{"Host":"filter.example.net"},"Dav":{"BaseUrl":"https://mail.example.net/SOGo/dav/"}},
                "split":{"Type":"imap","Linkable":true,"Imap":{"Host":"imap.example.com"},"Smtp":{"Host":"smtp.example.com","Security":"Tls"}},
                "third":{"Type":"imap","Linkable":true,"Hostname":"mail.example.com","Dav":{"BaseUrl":"https://dav.example.com:8443/","MaxConcurrentRequests":2}}
            }}
            """)), _check.Output);
        Assert.Equal("mailcow", options.BackEnd!.Id);
        Assert.Equal(["other", "split", "third"], options.LinkableServers.Select(server => server.Id));

        // Without an address there are no calendars, and SOGo is known by its path.
        Assert.Equal([new(new("https://mail.example.net/SOGo/dav/"), IsSogo: true, MaxConcurrentRequests: 4), null, new(new("https://dav.example.com:8443/"), IsSogo: false, MaxConcurrentRequests: 2)],
            options.LinkableServers.Select(server => server.Dav));
        Assert.Contains("dav https://dav.example.com:8443/", _check.Output);
        Assert.Contains("no calendars", _check.Output);
        var (other, split) = (options.LinkableServers[0], options.LinkableServers[1]);
        Assert.Equal((new EndpointOptions("mail.example.net", 993) { ServerName = "mail.example.net" }, new EndpointOptions("mail.example.net", 587) { ServerName = "mail.example.net", Security = TransportSecurity.StartTls },
            new EndpointOptions("filter.example.net", 4190) { ServerName = "filter.example.net", Security = TransportSecurity.StartTls }), (other.Imap.Endpoint, other.Smtp, other.Filters.Endpoint));
        Assert.Equal((new EndpointOptions("smtp.example.com", 465) { ServerName = "smtp.example.com" }, null, "imap.example.com"), (split.Smtp, split.Filters.Endpoint, split.Hostname));
        Assert.Contains("Accounts can be added of other [Other Mail]", _check.Output);

        Assert.False(_check.Run(out _, Merge("""{"BackEnds":{"other":{"Type":"imap","Linkable":true,"Imap":{"Host":"imap.example.com"}}}}""")));
        Assert.Equal(("CFG203", "Cowlook:BackEnds:other:Hostname"), Assert.Single(_check.Errors.Select(error => (error.Code, error.Key))));
    }

    /// <summary>In a Docker network the services have the names of their containers. Browsers and certificates still go by the name of mailcow.</summary>
    [Fact]
    public void Every_service_of_mailcow_can_be_somewhere_else()
    {
        Assert.True(_check.Run(out var options, Merge("""
            {"BackEnds":{"mailcow":{"Web":{"Host":"nginx-mailcow","Port":8443},"Imap":{"Host":"dovecot_1","ServerName":"imap.example.org"},"Smtp":{"Host":"192.0.2.9","Port":10465},"Sieve":{"Port":14190}}}}
            """)), _check.Output);
        var backEnd = options!.BackEnd!;
        Assert.Equal(("https://mail.example.org/", new("nginx-mailcow", 8443)), (backEnd.WebUrl.AbsoluteUri, backEnd.Web));

        // Calendars come from the same web server.
        Assert.Equal(("https://mail.example.org/SOGo/dav/", backEnd.Web), (backEnd.Dav!.BaseUrl.AbsoluteUri, backEnd.Dav.Endpoint));
        Assert.Equal(new("dovecot_1", 993) { ServerName = "imap.example.org" }, backEnd.Imap.Endpoint);
        Assert.Equal(new("192.0.2.9", 10465), backEnd.Smtp);
        Assert.Equal(("mail.example.org", 14190, TransportSecurity.StartTls), (backEnd.Filters.Endpoint!.Host, backEnd.Filters.Endpoint.Port, backEnd.Filters.Endpoint.Security));
        Assert.Contains("https://mail.example.org/ at nginx-mailcow:8443", _check.Output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"BackEnds":{"mailcow":{"WebUrl":"https://admin.example.org:8443/"}}}""", null, "https://admin.example.org:8443/SOGo/dav/", null)]
    [InlineData("""{"BackEnds":{"mailcow":{"Web":{"Port":8443}}}}""", "mail.example.org:8443", "https://mail.example.org/SOGo/dav/", "mail.example.org:8443")]
    [InlineData("""{"BackEnds":{"mailcow":{"Web":{"Host":"nginx"},"Dav":{"Host":"sogo","Port":444}}}}""", "nginx:443", "https://mail.example.org/SOGo/dav/", "sogo:444")]
    [InlineData("""{"BackEnds":{"mailcow":{"Web":{"Host":"nginx"},"Dav":{"BaseUrl":"https://dav.example.org/SOGo/dav/"}}}}""", "nginx:443", "https://dav.example.org/SOGo/dav/", null)]
    [InlineData("""{"BackEnds":{"mailcow":{"Web":{"Host":"nginx"},"Dav":{"Host":"mail.example.org"}}}}""", "nginx:443", "https://mail.example.org/SOGo/dav/", "mail.example.org:443")]
    public void Calendars_follow_the_web_server_unless_they_have_a_place_of_their_own(string settings, string? web, string address, string? place)
    {
        Assert.True(_check.Run(out var options, Merge(settings)), _check.Output);
        var backEnd = options!.BackEnd!;
        Assert.Equal((web, address, place), (Show(backEnd.Web), backEnd.Dav!.BaseUrl.AbsoluteUri, Show(backEnd.Dav.Endpoint)));

        static string? Show(EndpointOptions? endpoint) => endpoint is null ? null : $"{endpoint.Host}:{endpoint.Port}";
    }

    [Fact]
    public void Outlook_needs_only_what_the_operator_has_registered()
    {
        Assert.True(_check.Run(out var options, Merge("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"3f9a","ClientSecretFile":"/etc/hostname"}}}}""")), _check.Output);
        var server = Assert.Single(options.LinkableServers);
        Assert.Equal(("outlook", "Outlook.com", true, true), (server.Type, server.DisplayName, server.IsLinkable, server.SavesSentCopies));
        Assert.Equal((new EndpointOptions("outlook.office365.com", 993) { ServerName = "outlook.office365.com" }, new EndpointOptions("smtp-mail.outlook.com", 587) { ServerName = "smtp-mail.outlook.com", Security = TransportSecurity.StartTls }),
            (server.Imap.Endpoint, server.Smtp));
        Assert.Equal((new Uri("https://login.microsoftonline.com/consumers/oauth2/v2.0/"), "3f9a"), (server.OAuth!.Authority, server.OAuth.ClientId));
        Assert.Equal((new GraphOptions(new("https://graph.microsoft.com/v1.0/"), Calendars: true, Contacts: true, Tasks: true), true), (server.Graph, server.HasCalendars));
        Assert.Equal("https://graph.microsoft.com/Calendars.ReadWrite https://graph.microsoft.com/Contacts.ReadWrite https://graph.microsoft.com/Tasks.ReadWrite", server.OAuth.GraphScope);

        // Nobody is asked for what the operator does not want.
        Assert.True(_check.Run(out options, Merge("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"3f9a","ClientSecretFile":"/etc/hostname"},"Graph":{"Calendars":false,"Contacts":false,"Tasks":false}}}}""")), _check.Output);
        Assert.Equal((null, null, false), (options.LinkableServers[0].Graph, options.LinkableServers[0].OAuth!.GraphScope, options.LinkableServers[0].HasCalendars));
        Assert.True(_check.Run(out options, Merge("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"3f9a","ClientSecretFile":"/etc/hostname"},"Graph":{"Calendars":false,"Tasks":false}}}}""")), _check.Output);
        Assert.Equal(("https://graph.microsoft.com/Contacts.ReadWrite", true), (options.LinkableServers[0].OAuth!.GraphScope, options.LinkableServers[0].HasCalendars));
        Assert.True(_check.Run(out options, Merge("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientId":"3f9a","ClientSecretFile":"/etc/hostname"}}}}""")), _check.Output);
        Assert.Contains("redirect address to register for outlook: https://webmail.example.org/auth/link/outlook/callback", _check.Output);

        Assert.False(_check.Run(out _, Merge("""{"BackEnds":{"outlook":{"Type":"outlook","OAuth2":{"ClientSecretFile":"/etc/hostname"}}}}""")));
        Assert.Equal(("CFG203", "Cowlook:BackEnds:outlook:OAuth2:ClientId"), Assert.Single(_check.Errors.Select(error => (error.Code, error.Key))));
    }

    [Fact]
    public void Development_needs_no_mail_server_and_says_which_protections_are_off()
    {
        const string file = """
            { "Cowlook": { "Hosting": { "PublicUrl": "http://localhost:5000" }, "Security": { "AllowInsecureCookies": true, "Csp": { "ReportOnly": true } } } }
            """;
        Assert.True(_check.Run(out var options, file, "Development", "--strict"), _check.Output);
        Assert.Equal(("imap", new EndpointOptions("localhost", 1143) { Security = TransportSecurity.None }), (options.BackEnd?.Type, options.BackEnd?.Imap.Endpoint));
        Assert.Contains("Insecure settings: Security:AllowInsecureCookies, Security:Csp:ReportOnly", _check.Output);

        Assert.False(_check.Run(out _, file));
        Assert.Equal(["CFG300", "CFG321", "CFG330", "CFG330"], _check.Errors.Select(error => error.Code));
    }

    [Fact]
    public void The_fingerprint_changes_with_a_setting_and_not_with_a_secret()
    {
        var first = Fingerprint(ConfigurationCheck.Example);
        _check.WriteSecret("db.password", "another");
        Assert.Equal(first, Fingerprint(ConfigurationCheck.Example));
        Assert.NotEqual(first, Fingerprint(Merge("""{"Updates":{"Check":false}}""")));

        string Fingerprint(string file)
        {
            Assert.True(_check.Run(out var _, file), _check.Output);
            return _check.Output.Split('\n').Single(line => line.StartsWith("Configuration fingerprint", StringComparison.Ordinal));
        }
    }

    /// <summary>The table of plan/00-r1-core.md, section 7.1, as far as it is built.</summary>
    [Fact]
    public void The_keys_and_defaults_are_those_of_the_plan()
    {
        var expected = new Dictionary<string, string>
        {
            ["Hosting:PublicUrl"] = "https://webmail.example.org/",
            ["Hosting:AdditionalUrls"] = "(not set)",
            ["Hosting:TrustedProxies"] = "(not set)",
            ["Hosting:MaxUploadSize"] = "128MiB",
            ["Session:IdleTimeout"] = "7.00:00:00",
            ["Session:AbsoluteTimeout"] = "30.00:00:00",
            ["Broker:TokenFile"] = "broker.token",
            ["BackEnds:mailcow:Type"] = "mailcow",
            ["BackEnds:mailcow:DisplayName"] = "mailcow",
            ["BackEnds:mailcow:Hostname"] = "mail.example.org",
            ["BackEnds:mailcow:WebUrl"] = "https://mail.example.org/",
            ["BackEnds:mailcow:Web:Host"] = "(not set)",
            ["BackEnds:mailcow:Web:Port"] = "443",
            ["BackEnds:mailcow:Web:ServerName"] = "(not set)",
            ["BackEnds:mailcow:AllowedUsers"] = "(not set)",
            ["BackEnds:mailcow:OAuth2:ClientId"] = "3f9a1c0b7d2e",
            ["BackEnds:mailcow:OAuth2:ClientSecretFile"] = "mailcow-oauth.secret",
            ["BackEnds:mailcow:MailcowApi:KeyFile"] = "mailcow-api.key",
            ["BackEnds:mailcow:Credentials:AppPassword:InstanceLabel"] = "webmail.example.org",
            ["BackEnds:mailcow:Imap:Host"] = "mail.example.org",
            ["BackEnds:mailcow:Imap:Port"] = "993",
            ["BackEnds:mailcow:Imap:ServerName"] = "(not set)",
            ["BackEnds:mailcow:Imap:MaxConnections"] = "400",
            ["BackEnds:mailcow:Dav:BaseUrl"] = "https://mail.example.org/SOGo/dav/",
            ["BackEnds:mailcow:Dav:Host"] = "(not set)",
            ["BackEnds:mailcow:Dav:Port"] = "443",
            ["BackEnds:mailcow:Dav:ServerName"] = "(not set)",
            ["BackEnds:mailcow:Dav:MaxConcurrentRequests"] = "4",
            ["BackEnds:mailcow:Quarantine:Enabled"] = "false",
            ["BackEnds:mailcow:TemporaryAddresses:Enabled"] = "false",
            ["BackEnds:mailcow:SpamFilter:Enabled"] = "false",
            ["BackEnds:mailcow:Smtp:Host"] = "mail.example.org",
            ["BackEnds:mailcow:Smtp:Port"] = "465",
            ["BackEnds:mailcow:Smtp:ServerName"] = "(not set)",
            ["BackEnds:mailcow:Sieve:Host"] = "mail.example.org",
            ["BackEnds:mailcow:Sieve:Port"] = "4190",
            ["BackEnds:mailcow:Sieve:ServerName"] = "(not set)",
            ["BackEnds:mailcow:Rules:AllowedRedirectDomains"] = "(not set)",
            ["BackEnds:mailcow:Tls:TrustAnchorFile"] = "(not set)",
            ["BackEnds:mailcow:Identities:AllowFreeFormFrom"] = "true",
            ["BackEnds:mailcow:Identities:WhenServerDoesNotEnforce"] = "Refuse",
            ["BackEnds:mailcow:Identities:SenderHeader"] = "false",
            ["Storage:Database:ConnectionString"] = "Host=cowlook-db;Database=cowlook;Username=cowlook",
            ["Storage:Database:PasswordFile"] = "db.password",
            ["Storage:Blobs:QuotaTotal"] = "20GiB",
            ["Storage:MinFreeSpace"] = "10GiB",
            ["DataProtection:CertificateFile"] = "(not set)",
            ["DataProtection:CertificatePasswordFile"] = "(not set)",
            ["Retention:BodyIdleExpiry"] = "14.00:00:00",
            ["Retention:AccountPurgeAfter"] = "30.00:00:00",
            ["Retention:AuditLogAge"] = "180.00:00:00",
            ["Rendering:TextOnly"] = "false",
            ["RemoteContent:Enabled"] = "true",
            ["Outbound:AdditionalDeniedNetworks"] = "(not set)",
            ["Outbound:AllowedCalendarNetworks"] = "(not set)",
            ["Ui:ProductName"] = "cowlook",
            ["Ui:HelpUrl"] = "(not set)",
            ["Ui:SupportUrl"] = "(not set)",
            ["Ui:BrandColor"] = "(not set)",
            ["Ui:BrandingDirectory"] = "(not set)",
            ["Ui:DefaultCulture"] = "en",
            ["Ui:MeetingUrl"] = "(not set)",
            ["Updates:Check"] = "true",
            ["Updates:Image"] = "(not set)",
            ["Notifications:Push"] = "true",
            ["Publishing:Calendars"] = "false",
            ["Publishing:Keys"] = "false",
            ["Diagnostics:ProtocolTrace:Accounts"] = "(not set)"
        };
        Assert.True(_check.Run(out _, Without("\"TrustedProxies\": [ \"172.30.0.1\" ]")
            .Replace("\"DisplayName\": \"Example Mail\",", "", StringComparison.Ordinal), arguments: "--print"), _check.Output);
        var actual = _check.Output.Split('\n').Where(line => line.StartsWith("Cowlook:", StringComparison.Ordinal))
            .Select(line => line["Cowlook:".Length..line.LastIndexOf("  [", StringComparison.Ordinal)].Split(" = ", 2))
            .ToDictionary(parts => parts[0], parts => parts[1].StartsWith("***", StringComparison.Ordinal)
                ? Path.GetFileName(parts[1].Split(' ')[1]) : parts[1]);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void An_organisation_gives_its_colour_its_help_and_its_logo()
    {
        WriteLogo("logo.svg", "<svg xmlns='http://www.w3.org/2000/svg'/>"u8);
        Assert.True(_check.Run(out var options, Merge("""{"Ui":{"BrandColor":"#FFD400","SupportUrl":"mailto:help@example.org"}}"""), arguments: "--strict"), _check.Output);
        Assert.Equal(("#ffd400", "mailto:help@example.org"), (options.Ui.Brand?.Color, options.Ui.SupportUrl?.AbsoluteUri));
        Assert.Equal(Path.Combine(_check.Root, "config", "branding"), options.Ui.BrandingDirectory);
    }

    [Theory]
    [InlineData("logo.png", "<svg/>", 0, true)]
    [InlineData("logo.svg", "no picture", 0, true)]
    [InlineData("logo.svg", "<svg/>", 262_144, true)]
    [InlineData("brand.svg", "<svg/>", 0, false)]
    public void A_logo_nobody_can_use_is_reported(string name, string content, int padding, bool isError)
    {
        WriteLogo(name, System.Text.Encoding.UTF8.GetBytes(content + new string(' ', padding)));
        Assert.Equal(!isError, _check.Run(out _));
        Assert.Equal((isError ? "E CFG423" : "W CFG424", "Cowlook:Ui:BrandingDirectory"), (Assert.Single(_check.Findings).Code, _check.Findings[0].Key));
    }

    private void WriteLogo(string name, ReadOnlySpan<byte> content)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_check.Root, "config", "branding"));
        File.WriteAllBytes(Path.Combine(directory.FullName, name), content);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("serve", false)]
    [InlineData("serve --config a.json", false)]
    [InlineData("check-config --broker --print --strict --config a.json", true)]
    [InlineData("--urls http://localhost:1", false)]
    [InlineData("--environment=Production --contentRoot=/app", false)]
    public void Sensible_arguments_are_understood(string line, bool isCheckOnly) =>
        Assert.Equal(isCheckOnly, StartupArguments.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries))?.IsCheckOnly);

    [Theory]
    [InlineData("start")]
    [InlineData("serve --print")]
    [InlineData("serve --config")]
    [InlineData("check-config --config --print")]
    [InlineData("serve --probe")]
    [InlineData("serve --environment=Production")]
    public void Any_other_argument_prints_the_usage(string line) => Assert.Null(StartupArguments.Parse(line.Split(' ')));

    private static string Without(string line)
    {
        Assert.Contains(line, ConfigurationCheck.Example);
        return ConfigurationCheck.Example.Replace(line, "", StringComparison.Ordinal);
    }

    /// <summary>The example with some keys changed or added, each on a line of its own.</summary>
    private static string Merge(string changes)
    {
        var options = new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip };
        var file = System.Text.Json.Nodes.JsonNode.Parse(ConfigurationCheck.Example, documentOptions: options)!;
        Apply(file["Cowlook"]!.AsObject(), System.Text.Json.Nodes.JsonNode.Parse(changes)!.AsObject());
        return file.ToString();

        static void Apply(System.Text.Json.Nodes.JsonObject target, System.Text.Json.Nodes.JsonObject source)
        {
            foreach (var (name, value) in source)
            {
                if (value is System.Text.Json.Nodes.JsonObject child && target[name] is System.Text.Json.Nodes.JsonObject existing)
                {
                    Apply(existing, child);
                }
                else
                {
                    target[name] = value?.DeepClone();
                }
            }
        }
    }

    /// <summary>Environment variables for the length of a test. The tests of one class run one after the other.</summary>
    private sealed class Variables : IDisposable
    {
        private readonly string[] _names;

        public Variables(params (string Name, string Value)[] variables)
        {
            _names = [.. variables.Select(variable => variable.Name)];
            foreach (var (name, value) in variables)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public void Dispose()
        {
            foreach (var name in _names)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }

    [Fact]
    public void Log_levels_change_with_the_file_and_nothing_else_does()
    {
        using var check = new ConfigurationCheck();
        WriteFile("Information", "https://webmail.example.org/", new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var file = InstallationFile.Read(check.File, [])!;
        file.KeepOnly(ConfigurationReader.Root, InstallationFile.LogLevels);
        var configuration = new ConfigurationManager();
        ((IConfigurationBuilder)configuration).Add(file);
        var changes = 0;
        using var registration = ChangeToken.OnChange(((IConfiguration)configuration).GetReloadToken, () => changes++);

        AssertLevel(null, hasChanged: false, "Information", 0);
        WriteFile("Debug", "https://elsewhere.example.org/", new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        AssertLevel(null, hasChanged: true, "Debug", 1);
        AssertLevel(null, hasChanged: false, "Debug", 1);

        // Somebody is still typing. What applied before goes on, and it is said once.
        File.WriteAllText(check.File, "{ \"Logging\": {");
        AssertLevel("CFG102", hasChanged: false, "Debug", 1);
        AssertLevel(null, hasChanged: false, "Debug", 1);
        File.Delete(check.File);
        AssertLevel("CFG100", hasChanged: false, "Debug", 1);
        WriteFile("Trace", "https://webmail.example.org/", new(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));
        AssertLevel(null, hasChanged: true, "Trace", 2);

        void WriteFile(string level, string publicUrl, DateTime time)
        {
            File.WriteAllText(check.File, $$"""{ "Cowlook": { "Hosting": { "PublicUrl": "{{publicUrl}}" } }, "Logging": { "LogLevel": { "Cowlook": "{{level}}" } } }""");
            File.SetLastWriteTimeUtc(check.File, time);
        }

        void AssertLevel(string? code, bool hasChanged, string level, int count)
        {
            var problem = file.RefreshLogLevels(out var changed);
            Assert.Equal((code, hasChanged, level, count, "https://webmail.example.org/"),
                (problem?.Split(' ')[1], changed, configuration["Logging:LogLevel:Cowlook"], changes, configuration["Cowlook:Hosting:PublicUrl"]));
        }
    }

    [Fact]
    public void Every_failed_connection_has_its_code()
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        ConnectionCheck.Write(output,
        [
            new("imap", "mail:993"), new("smtp", "mail:465", "?", ProbeFailure.UnknownName), new("sieve", "mail:4190", "?", ProbeFailure.NoConnection),
            new("dav", "mail:443", "?", ProbeFailure.Certificate), new("imap", "mail:143", "?", ProbeFailure.Unexpected), new("broker", "", "?", ProbeFailure.NoConnection),
            new("mailcow API", "mail", "?", ProbeFailure.KeyRefused), new("mailcow OAuth2", "mail", "?", ProbeFailure.ClientRefused),
            new("database", "PostgreSQL", "?", ProbeFailure.NoConnection), new("database", "PostgreSQL", "?", ProbeFailure.Unexpected),
            new("database", "", "?", ProbeFailure.OtherBackEnd)
        ]);
        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(["W CFG305 database", "E PRB500 database", "E PRB501 database", "W PRB510 smtp", "W PRB511 sieve", "W PRB512 dav", "W PRB513 imap", "W PRB519 broker", "W PRB520 mailcow", "W PRB521 mailcow", "ok imap"],
            lines[1..^1].Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(line.StartsWith("ok", StringComparison.Ordinal) ? 2 : 3))));
        Assert.Equal("Result: 10 of 11 do not work (exit code 69).", lines[^1]);
    }
}
