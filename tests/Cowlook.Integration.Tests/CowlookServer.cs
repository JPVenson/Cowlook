using Cowlook.Integration.Tests;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Development;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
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

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await File.WriteAllTextAsync(_passwordFile, Password);

        // As in production, cowlook owns its database but is not a superuser.
        foreach (var statement in new[] { $"CREATE ROLE cowlook LOGIN PASSWORD '{Password}'", "CREATE DATABASE cowlook OWNER cowlook" })
        {
            var result = await _postgres.ExecScriptAsync(statement);
            Assert.True(result.ExitCode == 0, result.Stderr);
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        File.Delete(_passwordFile);
    }

    /// <summary>Starts a second server on the same database, as after a restart.</summary>
    public WebApplicationFactory<Program> Restart(TimeProvider? clock = null, params (string Key, string Value)[] settings) =>
        WithWebHostBuilder(host =>
        {
            foreach (var (key, value) in settings)
            {
                host.UseSetting(key, value);
            }

            if (clock is not null)
            {
                host.ConfigureTestServices(services => services.AddSingleton(clock));
            }
        });

    /// <summary>Signs in somebody nobody else in this run is.</summary>
    internal async Task<TestUser> SignInAsync()
    {
        var name = Guid.NewGuid().ToString("N");
        return await Services.InScopeAsync(null, async services =>
        {
            var scope = await services.GetRequiredService<IPrincipalService>()
                .FindOrCreateAsync(DevelopmentSignInService.IdentityFor(name), CancellationToken.None);
            await services.GetRequiredService<IDevelopmentMailboxService>().PrepareAsync(scope, CancellationToken.None);
            var created = await services.GetRequiredService<ISessionService>()
                .CreateAsync(scope, "test", isSharedComputer: false, CancellationToken.None);
            return new TestUser(name, scope, created.Secret);
        });
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Cowlook:Storage:Database:ConnectionString",
            $"Host={_postgres.Hostname};Port={_postgres.GetMappedPublicPort(5432)};Database=cowlook;Username=cowlook");
        builder.UseSetting("Cowlook:Storage:Database:PasswordFile", _passwordFile);
    }
}
