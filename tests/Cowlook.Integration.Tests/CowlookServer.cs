using System.Text.Json.Nodes;
using Cowlook.Core.Configuration;
using Cowlook.Integration.Tests;
using Cowlook.Persistence;
using Cowlook.Server.Management;
using Cowlook.Server.Services.Operations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(CowlookServer))]

namespace Cowlook.Integration.Tests;

/// <summary>One server on one empty PostgreSQL for the whole assembly. Tests stay apart by signing in as different people.</summary>
public sealed class CowlookServer : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string Password = "integration-only";

    private PostgreSqlContainer _postgres;
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, $"installation-{Guid.NewGuid():N}");
    private string _database = "";

    public MailServer Mail { get; } = new();

    internal FakeSubmission Submission { get; } = new();

    /// <summary>The mail server people may add accounts of. It has the same mailboxes but tells less about them, and sends by itself.</summary>
    internal ModestServer PartnerMail { get; } = new(() => MailServer.Current.Imap, ModestServer.Usual);

    internal FakeSubmission PartnerSubmission { get; } = new(maxSize: 10_000_000);

    /// <summary>In the place of Outlook.com: no passwords, only tokens of its sign-in service, and it files what it sends under an id of its own.</summary>
    internal IdentityServer Identity { get; } = new();

    internal GraphServer Graph { get; }

    internal ModestServer OutlookMail { get; }

    internal FakeSubmission OutlookSubmission { get; }

    public DavServer Calendars { get; } = new();

    public DavServer PartnerCalendars { get; } = new();

    public CowlookServer()
    {
        // The library starts a helper that removes containers of crashed runs, and waits for its log by wall-clock time.
        // The clock of a WSL machine can step back by seconds, and then it waits in vain. DisposeAsync does the same job.
        TestcontainersSettings.ResourceReaperEnabled = false;
        _postgres = CreatePostgres();
        Graph = new(Identity);
        OutlookMail = new(() => MailServer.Current.Imap, "QRESYNC", "CONDSTORE", "ESEARCH", "LIST-STATUS", "PREVIEW", "PREVIEW=FUZZY") { TakesToken = Identity.Takes };
        OutlookSubmission = new() { TakesToken = Identity.Takes, Accepted = FileSentAsync };
    }

    private async Task FileSentAsync(string user, string data)
    {
        var message = await MimeKit.MimeMessage.LoadAsync(new MemoryStream(System.Text.Encoding.Latin1.GetBytes(data)));
        message.MessageId = $"{Guid.NewGuid():N}@prod.outlook.example";
        await Mail.DeliverAsync(user, "Sent", message);
    }

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(StartPostgresAsync(), Mail.StartAsync(), Calendars.StartAsync(), PartnerCalendars.StartAsync(isOwn: false), Identity.StartAsync(), Graph.StartAsync());

        // What a set-up script would create. Every server of this process finds it through the variable.
        Directory.CreateDirectory(Path.Combine(_root, "keys"));
        Directory.CreateDirectory(Path.Combine(_root, "secrets"));
        await File.WriteAllTextAsync(Path.Combine(_root, "secrets", "db.password"), Password);
        await File.WriteAllTextAsync(Path.Combine(_root, "secrets", "broker.token"), new string('t', 32));
        await File.WriteAllTextAsync(Path.Combine(_root, "secrets", "outlook-oauth.secret"), IdentityServer.Secret);
        Environment.SetEnvironmentVariable("COWLOOK_ROOT_DIRECTORY", _root);
        Environment.SetEnvironmentVariable("COWLOOK_CONFIG_FILE", "");

        // As in production, cowlook owns its database but is not a superuser.
        await ExecuteAsAdministratorAsync($"CREATE ROLE cowlook LOGIN PASSWORD '{Password}'");
        _database = await CreateDatabaseAsync();

        // The factory is not safe against parallel first use, and the tests run in parallel.
        using var client = CreateClient();
        ApiDocument.Current = new(JsonNode.Parse(await client.GetStringAsync("openapi/v1.json"))!);
    }

    private static PostgreSqlContainer CreatePostgres() => new PostgreSqlBuilder("postgres:18.7").WithCommand(
            "-c", "max_connections=500", "-c", "fsync=off", "-c", "synchronous_commit=off", "-c", "full_page_writes=off").WithName($"cowlook-integration-{Guid.NewGuid():N}").Build();

    /// <summary>Its own start script waits by the clock on the wall, and ends itself if that one steps back meanwhile.</summary>
    private async Task StartPostgresAsync()
    {
        try
        {
            await _postgres.StartAsync();
        }
        catch (ContainerNotRunningException)
        {
            await _postgres.DisposeAsync();
            _postgres = CreatePostgres();
            await _postgres.StartAsync();
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        await Mail.DisposeAsync();
        Submission.Dispose();
        PartnerMail.Dispose();
        PartnerSubmission.Dispose();
        await Calendars.DisposeAsync();
        await PartnerCalendars.DisposeAsync();
        OutlookMail.Dispose();
        OutlookSubmission.Dispose();
        await Graph.DisposeAsync();
        await Identity.DisposeAsync();
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Creates an empty database, for a test that needs a server or a store of its own.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"cowlook_{Guid.NewGuid():N}";
        await ExecuteAsAdministratorAsync($"CREATE DATABASE {name} OWNER cowlook");
        return name;
    }

    /// <summary>What an installation has to say about itself outside of Development.</summary>
    public static readonly (string Key, string Value)[] ProductionSettings =
    [
        ("environment", "Production"),
        ("Cowlook:Hosting:PublicUrl", "https://mail.example"),
        ("Cowlook:BackEnds:mailcow:Type", "mailcow"),
        ("Cowlook:BackEnds:mailcow:Hostname", "mailcow.example"),
        ("Cowlook:BackEnds:mailcow:OAuth2:ClientId", "client"),
        ("Cowlook:BackEnds:partner:Imap:Security", "Tls"),
        ("Cowlook:BackEnds:partner:Smtp:Security", "Tls"),
        ("Cowlook:BackEnds:plain:Imap:Security", "Tls"),
        ("Cowlook:BackEnds:plain:Smtp:Security", "Tls"),
        ("Cowlook:BackEnds:outlook:Imap:Security", "Tls"),
        ("Cowlook:BackEnds:outlook:Smtp:Security", "Tls"),
        ("Cowlook:BackEnds:outlook:OAuth2:Authority", "https://sign-in.example/"),
        ("Cowlook:BackEnds:outlook:Graph:BaseUrl", "https://graph.example/")
    ];

    /// <summary>Where another server keeps its files. Whoever cleans up looks at everything there.</summary>
    public string DirectoryOf(string database) => Directory.CreateDirectory(Path.Combine(_root, "data", database)).FullName;

    /// <summary>Starts another server. Only one can use a database at a time.</summary>
    public WebApplicationFactory<Program> StartAnother(
        string database, TimeProvider? clock = null, params (string Key, string Value)[] settings) =>
        WithWebHostBuilder(host =>
        {
            host.UseSetting("Cowlook:Storage:Database:ConnectionString", ConnectionString(database));
            foreach (var (key, value) in settings)
            {
                host.UseSetting(key, value);
            }

            host.ConfigureTestServices(services =>
            {
                services.AddSingleton(provider => provider.GetRequiredService<CowlookOptions>().Storage with { RootDirectory = DirectoryOf(database) });
                if (clock is not null)
                {
                    services.AddSingleton(clock);
                }
            });
        });

    /// <summary>For a process of its own, or a tool of PostgreSQL.</summary>
    public (string ConnectionString, string Password) GetAccess(string database) => (ConnectionString(database), Password);

    internal PostgreSqlContainer Postgres => _postgres;

    /// <summary>The store without a server around it.</summary>
    public ServiceProvider OpenStore(string database) => new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
        .AddCowlookPersistence($"{ConnectionString(database)};Password={Password}").BuildServiceProvider();

    public async Task ExecuteAsAdministratorAsync(string sql, string? database = null)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Pooling = false };
        connectionString.Database = database ?? connectionString.Database;
        await using var connection = new NpgsqlConnection(connectionString.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Cowlook:Storage:Database:ConnectionString", ConnectionString(_database));

        // The id is the one of an installation with mailcow, so that a test for production only changes the type.
        builder.UseSetting("Cowlook:BackEnds:mailcow:Type", "imap");
        builder.UseSetting("Cowlook:BackEnds:mailcow:Hostname", "localhost");
        builder.UseSetting("Cowlook:BackEnds:mailcow:Imap:Port", $"{Mail.Imap.Port}");

        // Every test invents people who stay connected for a while. No installation has as many at the same time.
        builder.UseSetting("Cowlook:BackEnds:mailcow:Imap:MaxConnections", "10000");
        builder.UseSetting("Cowlook:BackEnds:mailcow:Smtp:Port", $"{Submission.Port}");
        builder.UseSetting("Cowlook:BackEnds:mailcow:Sieve:Port", $"{Mail.Sieve.Port}");
        builder.UseSetting("Cowlook:BackEnds:mailcow:Dav:BaseUrl", Calendars.BaseUrl.AbsoluteUri);
        builder.UseSetting("Cowlook:BackEnds:mailcow:Dav:MaxConcurrentRequests", "20");

        // The same mailboxes twice: once with calendars, once with mail only.
        foreach (var (id, name) in new[] { ("partner", "Partner Mail"), ("plain", "Plain Mail") })
        {
            builder.UseSetting($"Cowlook:BackEnds:{id}:Type", "imap");
            builder.UseSetting($"Cowlook:BackEnds:{id}:Linkable", "true");
            builder.UseSetting($"Cowlook:BackEnds:{id}:DisplayName", name);
            builder.UseSetting($"Cowlook:BackEnds:{id}:Hostname", "127.0.0.1");
            builder.UseSetting($"Cowlook:BackEnds:{id}:Imap:Port", $"{PartnerMail.Endpoint.Port}");
            builder.UseSetting($"Cowlook:BackEnds:{id}:Imap:Security", "None");
            builder.UseSetting($"Cowlook:BackEnds:{id}:Smtp:Port", $"{PartnerSubmission.Port}");
            builder.UseSetting($"Cowlook:BackEnds:{id}:Smtp:Security", "None");
        }

        builder.UseSetting("Cowlook:BackEnds:partner:Dav:BaseUrl", PartnerCalendars.BaseUrl.AbsoluteUri);
        builder.UseSetting("Cowlook:BackEnds:outlook:Type", "outlook");
        builder.UseSetting("Cowlook:BackEnds:outlook:OAuth2:ClientId", IdentityServer.ClientId);
        builder.UseSetting("Cowlook:BackEnds:outlook:OAuth2:Authority", Identity.Address.AbsoluteUri);
        builder.UseSetting("Cowlook:BackEnds:outlook:Graph:BaseUrl", Graph.Address.AbsoluteUri);
        builder.UseSetting("Cowlook:BackEnds:outlook:Imap:Host", "127.0.0.1");
        builder.UseSetting("Cowlook:BackEnds:outlook:Imap:Port", $"{OutlookMail.Endpoint.Port}");
        builder.UseSetting("Cowlook:BackEnds:outlook:Imap:Security", "None");
        builder.UseSetting("Cowlook:BackEnds:outlook:Smtp:Host", "127.0.0.1");
        builder.UseSetting("Cowlook:BackEnds:outlook:Smtp:Port", $"{OutlookSubmission.Port}");
        builder.UseSetting("Cowlook:BackEnds:outlook:Smtp:Security", "None");
        builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<CowlookDbContext>(options => options.AddInterceptors(new OwnerConditionInterceptor()));
            services.AddSingleton<IDiskSpace, FakeDisk>();
            services.AddSingleton<TimeProvider>(new SteadyClock());

            // All servers of a run have one root directory, so they would fight for the socket. Processes of their own test it.
            services.Remove(services.Single(service => service.ImplementationType == typeof(ManagementListener)));
        });
    }

    private string ConnectionString(string database) =>
        $"Host={_postgres.Hostname};Port={_postgres.GetMappedPublicPort(5432)};Database={database};Username=cowlook";
}
