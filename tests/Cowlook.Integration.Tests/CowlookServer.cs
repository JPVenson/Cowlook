using System.Text.Json.Nodes;
using Cowlook.Integration.Tests;
using Cowlook.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

[assembly: AssemblyFixture(typeof(CowlookServer))]

namespace Cowlook.Integration.Tests;

/// <summary>One server on one empty PostgreSQL for the whole assembly. Tests stay apart by signing in as different people.</summary>
public sealed class CowlookServer : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string Password = "integration-only";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7").Build();
    private readonly string _passwordFile = Path.Combine(AppContext.BaseDirectory, $"{Guid.NewGuid():N}.password");
    private string _database = "";

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await File.WriteAllTextAsync(_passwordFile, Password);

        // As in production, cowlook owns its database but is not a superuser.
        await ExecuteAsAdministratorAsync($"CREATE ROLE cowlook LOGIN PASSWORD '{Password}'");
        _database = await CreateDatabaseAsync();

        // The factory is not safe against parallel first use, and the tests run in parallel.
        using var client = CreateClient();
        ApiDocument.Current = new(JsonNode.Parse(await client.GetStringAsync("openapi/v1.json"))!);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        File.Delete(_passwordFile);
    }

    /// <summary>Creates an empty database, for a test that needs a server or a store of its own.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"cowlook_{Guid.NewGuid():N}";
        await ExecuteAsAdministratorAsync($"CREATE DATABASE {name} OWNER cowlook");
        return name;
    }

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

            if (clock is not null)
            {
                host.ConfigureTestServices(services => services.AddSingleton(clock));
            }
        });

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
        builder.UseSetting("Cowlook:Storage:Database:PasswordFile", _passwordFile);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<CowlookDbContext>(
            options => options.AddInterceptors(new OwnerConditionInterceptor())));
    }

    private string ConnectionString(string database) =>
        $"Host={_postgres.Hostname};Port={_postgres.GetMappedPublicPort(5432)};Database={database};Username=cowlook";
}
