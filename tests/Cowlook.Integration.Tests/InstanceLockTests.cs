using System.Net;
using Cowlook.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>One server per database (architecture/12, section 7.2, steps 4 to 6).</summary>
public sealed class InstanceLockTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_second_server_on_the_same_database_does_not_start()
    {
        var database = await server.CreateDatabaseAsync();
        await using (var first = server.StartAnother(database))
        {
            Assert.Equal(HttpStatusCode.OK, await AskAsync(first));
            await using var second = server.StartAnother(database);
            await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(second));
            Assert.Equal(HttpStatusCode.OK, await AskAsync(first));
        }

        await using var successor = server.StartAnother(database);
        Assert.Equal(HttpStatusCode.OK, await AskAsync(successor));

        async Task<HttpStatusCode> AskAsync(WebApplicationFactory<Program> instance)
        {
            using var client = instance.CreateClient();
            using var response = await client.GetAsync("health", _token);
            return response.StatusCode;
        }
    }

    [Fact]
    public async Task A_lost_connection_releases_the_lock_and_the_faster_server_gets_it()
    {
        var database = await server.CreateDatabaseAsync();
        await using var first = server.OpenStore(database);
        await using var second = server.OpenStore(database);
        Assert.True(await HoldAsync(first));
        Assert.True(await HoldAsync(first));
        Assert.False(await HoldAsync(second));

        await BreakConnectionsAsync();
        Assert.True(await HoldAsync(first));
        Assert.False(await HoldAsync(second));

        await BreakConnectionsAsync();
        Assert.True(await HoldAsync(second));
        Assert.False(await HoldAsync(first));

        Task<bool> HoldAsync(ServiceProvider store) => store.GetRequiredService<ISingleInstanceLock>().HoldAsync(_token);

        Task BreakConnectionsAsync() => server.ExecuteAsAdministratorAsync(
            $"SELECT pg_terminate_backend(pid, 5000) FROM pg_stat_activity WHERE datname = '{database}'");
    }

    [Fact]
    public async Task A_schema_from_a_newer_build_is_left_alone()
    {
        var database = await server.CreateDatabaseAsync();
        Assert.True(await PrepareAsync());
        await server.ExecuteAsAdministratorAsync(
            """INSERT INTO "__EFMigrationsHistory" VALUES ('99990101000000_FromTheFuture', '99.0.0')""", database);
        Assert.False(await PrepareAsync());

        async Task<bool> PrepareAsync()
        {
            await using var store = server.OpenStore(database);
            return await store.InScopeAsync(null, services => services.GetRequiredService<IDatabaseStartup>().PrepareAsync(_token));
        }
    }
}
