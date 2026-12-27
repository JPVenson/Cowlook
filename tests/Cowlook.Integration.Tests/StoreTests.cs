using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Schema, isolation and transactions (architecture/06, sections 5, 10 and 15).</summary>
public sealed class StoreTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public Task The_migrations_create_exactly_the_model() => server.Services.InScopeAsync(null, async services =>
    {
        var database = services.GetRequiredService<CowlookDbContext>().Database;
        Assert.Empty(await database.GetPendingMigrationsAsync(_token));
        Assert.False(database.HasPendingModelChanges());
        Assert.Equal([false], await database.SqlQuery<bool>(
            $"SELECT rolsuper AS \"Value\" FROM pg_roles WHERE rolname = current_user").ToListAsync(_token));
    });

    [Fact]
    public Task Every_table_has_an_owner_filter() => server.Services.InScopeAsync(null, services =>
    {
        var types = services.GetRequiredService<CowlookDbContext>().Model.GetEntityTypes().ToArray();
        Assert.Equal(7, types.Length);
        Assert.All(types, type => Assert.True(type.GetDeclaredQueryFilters().Count != 0, type.Name));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Foreign_keys_carry_the_account_and_never_point_from_durable_to_rebuildable_tables() =>
        server.Services.InScopeAsync(null, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>().Database;
            Assert.Empty(await database.SqlQuery<string>($"""
                SELECT c.conname::text AS "Value"
                  FROM pg_constraint c
                  JOIN pg_class child ON child.oid = c.conrelid
                  JOIN pg_class parent ON parent.oid = c.confrelid
                 WHERE c.contype = 'f' AND child.relnamespace::regnamespace::text = 'core'
                   AND parent.relnamespace::regnamespace::text IN ('auth', 'cache')
                """).ToListAsync(_token));
            Assert.Empty(await database.SqlQuery<string>($"""
                SELECT c.conname::text AS "Value"
                  FROM pg_constraint c
                 WHERE c.contype = 'f'
                   AND EXISTS (SELECT FROM pg_attribute a WHERE a.attrelid = c.confrelid AND a.attname = 'account_id')
                   AND NOT EXISTS (SELECT FROM pg_attribute a
                                    WHERE a.attrelid = c.conrelid AND a.attname = 'account_id' AND a.attnum = ANY (c.conkey))
                """).ToListAsync(_token));
        });

    [Fact]
    public async Task A_query_without_a_scope_sees_no_rows_and_with_a_scope_only_those_of_its_principal()
    {
        var (user, _) = (await server.SignInAsync(), await server.SignInAsync());
        var unscoped = await CountRowsAsync(null);
        Assert.All(unscoped, count => Assert.Equal(0, count));
        var scoped = await CountRowsAsync(user.Scope);
        Assert.Equal([1, 1, 2, 1, 6, 6, 1], scoped);

        Task<int[]> CountRowsAsync(PrincipalScope? scope) => server.Services.InScopeAsync(scope, async services =>
        {
            // Deliberately without any condition: this is the mistake the filters have to catch.
            var database = services.GetRequiredService<CowlookDbContext>();
            return new[]
            {
                await database.Principals.CountAsync(_token), await database.Accounts.CountAsync(_token),
                await database.ChangeScopes.CountAsync(_token), await database.UserSettings.CountAsync(_token),
                await database.Containers.CountAsync(_token), await database.Folders.CountAsync(_token),
                await database.Sessions.CountAsync(_token)
            };
        });
    }

    [Fact]
    public async Task Repositories_treat_the_ids_of_somebody_else_like_unknown_ones()
    {
        var (owner, other) = (await server.SignInAsync(), await server.SignInAsync());
        var (account, folder) = await server.Services.InScopeAsync(owner.Scope, async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(owner.Scope, _token));
            var folders = await services.GetRequiredService<IFolderRepository>().ListAsync(owner.Scope, [account.Id], _token);
            return (account, folders[0]);
        });

        await server.Services.InScopeAsync(other.Scope, async services =>
        {
            var folders = services.GetRequiredService<IFolderRepository>();
            Assert.Null(await folders.FindAsync(other.Scope, folder.Id, _token));
            Assert.Empty(await folders.ListAsync(other.Scope, [account.Id], _token));

            // Passing the scope of the owner does not help either: the filter still names the signed-in person.
            Assert.Null(await folders.FindAsync(owner.Scope, folder.Id, _token));
            Assert.Empty(await services.GetRequiredService<IAccountRepository>().ListAsync(owner.Scope, _token));
            Assert.Empty(await services.GetRequiredService<ISessionRepository>().ListActiveAsync(owner.Scope, _token));
            await Assert.ThrowsAsync<ResourceNotFoundException>(
                () => services.GetRequiredService<ISettingsRepository>().GetAsync(owner.Scope, _token));
            await Assert.ThrowsAsync<ResourceNotFoundException>(
                () => services.GetRequiredService<IPrincipalRepository>().GetAsync(owner.Scope, _token));

            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => services.GetRequiredService<IChangeScopeRepository>()
                .AdvanceAsync(new AccountScope(other.Scope.PrincipalId, account.Id), ChangeTypes.Folder, _token));
        });
    }

    [Fact]
    public async Task The_database_refuses_a_folder_that_points_into_another_account()
    {
        var (owner, other) = (await server.SignInAsync(), await server.SignInAsync());
        var foreignFolder = await server.Services.InScopeAsync(other.Scope,
            services => services.GetRequiredService<CowlookDbContext>().Folders.FirstAsync(_token));

        await server.Services.InScopeAsync(owner.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            var account = await database.Accounts.SingleAsync(_token);
            var id = Guid.CreateVersion7();
            database.Folders.Add(new FolderEntity
            {
                AccountId = account.Id,
                Id = id,
                Name = "Child",
                ParentId = foreignFolder.Id,
                Container = new ContainerEntity
                {
                    AccountId = account.Id, Id = id, Kind = ContainerEntity.MailFolder, RemoteKey = "Child", CreatedAt = DateTimeOffset.UtcNow
                }
            });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync(_token));
            Assert.Equal("23503", Assert.IsType<Npgsql.PostgresException>(error.InnerException).SqlState);
        });
    }

    [Fact]
    public async Task A_transaction_that_is_not_committed_leaves_nothing_behind()
    {
        var user = await server.SignInAsync();
        await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var settings = services.GetRequiredService<ISettingsRepository>();
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            var unitOfWork = services.GetRequiredService<IUnitOfWork>();
            await using (await unitOfWork.BeginAsync(_token))
            {
                var change = await changes.AdvanceAsync(user.Scope, ChangeTypes.Settings, _token);
                await settings.ReplaceAsync(user.Scope, new(change, new Dictionary<string, string> { ["a"] = "b" }), DateTimeOffset.UtcNow, _token);
            }

            // Neither the staged row nor the counter survives, not even within the same request.
            await using (var transaction = await unitOfWork.BeginAsync(_token))
            {
                Assert.Equal(1, await changes.AdvanceAsync(user.Scope, ChangeTypes.Settings, _token));
                await transaction.CommitAsync(_token);
            }

            Assert.Empty((await settings.GetAsync(user.Scope, _token)).ExplicitValues);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => changes.AdvanceAsync(user.Scope, ChangeTypes.Settings, _token));
        });
    }
}
