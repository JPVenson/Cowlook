using System.Text.Json;
using Cowlook.Contracts;
using Cowlook.Core.Errors;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Nobody reaches the rows of somebody else (architecture/06, section 10).</summary>
public sealed class IsolationTests(CowlookServer server)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private sealed record Victim(TestUser User, AccountId Account, FolderId Folder, SessionId Session)
    {
        public IEnumerable<Guid> Ids => [User.Scope.PrincipalId.Value, Account.Value, Folder.Value, Session.Value];
    }

    /// <summary>One attack per repository method. The first test fails when a method has none.</summary>
    private Dictionary<string, Func<IServiceProvider, PrincipalScope, Victim, Task<object?>>> Attacks => new()
    {
        ["IPrincipalRepository.GetAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IPrincipalRepository>().GetAsync(scope, _token),
        ["IPrincipalRepository.RecordSignInAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IPrincipalRepository>().RecordSignInAsync(scope, Now, _token)),
        ["IPrincipalRepository.DeleteAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IPrincipalRepository>().DeleteAsync(scope, _token)),
        ["IAppPasswordRepository.FindAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAppPasswordRepository>().FindAsync(new(scope.PrincipalId, victim.Account), _token),
        ["IAppPasswordRepository.DeleteAsync(AccountScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IAppPasswordRepository>().DeleteAsync(
                new(scope.PrincipalId, victim.Account), $"grant-{victim.Account.Value}", _token),
        ["IAppPasswordRepository.WithdrawAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<IAppPasswordRepository>().WithdrawAsync(scope, _token)),
        ["IAccountRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IAccountRepository>().ListAsync(scope, _token),
        ["IFolderRepository.ListAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IFolderRepository>().ListAsync(scope, [victim.Account], _token),
        ["IFolderRepository.FindAsync(PrincipalScope)"] = async (services, scope, victim) =>
            await services.GetRequiredService<IFolderRepository>().FindAsync(scope, victim.Folder, _token),
        ["IFolderRepository.UpdateCountsAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IFolderRepository>().UpdateCountsAsync(new(scope.PrincipalId, victim.Account),
                new Dictionary<FolderId, FolderCountsDto> { [victim.Folder] = new(666, 666) }, 666, _token)),
        ["ISettingsRepository.GetAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<ISettingsRepository>().GetAsync(scope, _token),
        ["ISettingsRepository.ReplaceAsync(PrincipalScope)"] = (services, scope, _) => CommitAsync(services, () =>
            services.GetRequiredService<ISettingsRepository>().ReplaceAsync(
                scope, new(666, new Dictionary<string, string> { ["stolen"] = "yes" }), Now, _token)),
        ["ISessionRepository.ListActiveAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<ISessionRepository>().ListActiveAsync(scope, _token),
        ["ISessionRepository.RecordActivityAsync(PrincipalScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().RecordActivityAsync(scope, victim.Session, Now.AddDays(1), _token)),
        ["ISessionRepository.EndAsync(PrincipalScope)"] = (services, scope, victim) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().EndAsync(scope, victim.Session, "stolen", Now, _token)),
        ["ISessionRepository.EndAllAsync(PrincipalScope)"] = (services, scope, _) =>
            RunAsync(services.GetRequiredService<ISessionRepository>().EndAllAsync(scope, "stolen", Now, _token)),
        ["IChangeScopeRepository.ListAsync(PrincipalScope)"] = async (services, scope, _) =>
            await services.GetRequiredService<IChangeScopeRepository>().ListAsync(scope, _token),
        ["IChangeScopeRepository.AdvanceAsync(PrincipalScope)"] = (services, scope, _) => CommitAsync(services, () =>
            services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(scope, "stolen", _token)),
        ["IChangeScopeRepository.AdvanceAsync(AccountScope)"] = (services, scope, victim) => CommitAsync(services, () =>
            services.GetRequiredService<IChangeScopeRepository>().AdvanceAsync(
                new AccountScope(scope.PrincipalId, victim.Account), "stolen", _token))
    };

    [Fact]
    public void Every_scoped_repository_method_has_an_attack()
    {
        var methods = typeof(IUnitOfWork).Assembly.GetExportedTypes()
            .Where(type => type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods().Select(method => (type, method, scope: method.GetParameters().FirstOrDefault()?.ParameterType)))
            .Where(entry => entry.method.Name != "Add" && (entry.scope == typeof(PrincipalScope) || entry.scope == typeof(AccountScope)))
            .Select(entry => $"{entry.type.Name}.{entry.method.Name}({entry.scope!.Name})");
        Assert.Equal(methods.Order(StringComparer.Ordinal), Attacks.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task No_repository_method_reads_or_changes_the_rows_of_somebody_else()
    {
        var victim = await CreateVictimAsync();
        var before = await SnapshotAsync(victim.User.Scope);
        foreach (var (name, attack) in Attacks)
        {
            var attacker = await TestUser.SignInAsync(server);

            // Once with the scope of the victim, once with the attacker's own scope and the ids of the victim.
            foreach (var claimed in new[] { victim.User.Scope, attacker.Scope })
            {
                var result = await server.Services.InScopeAsync(attacker.Scope, async services =>
                {
                    try
                    {
                        return await attack(services, claimed, victim);
                    }
                    catch (ResourceNotFoundException)
                    {
                        return null;
                    }
                });
                var json = JsonSerializer.Serialize(result);
                Assert.All(victim.Ids, id => Assert.False(json.Contains(id.ToString(), StringComparison.Ordinal), $"{name} returned {json}"));
                Assert.True(before == await SnapshotAsync(victim.User.Scope), $"{name} changed the rows of somebody else.");
            }
        }
    }

    [Fact]
    public async Task A_query_without_a_scope_sees_no_rows_and_with_a_scope_only_those_of_its_principal()
    {
        var user = await TestUser.SignInAsync(server);
        var unscoped = await server.Services.InScopeAsync(null, CountRowsAsync);
        Assert.All(unscoped, count => Assert.Equal(0, count));
        var scoped = await server.Services.InScopeAsync(user.Scope, CountRowsAsync);
        Assert.Equal([1, 1, 2, 1, 6, 6, 1], scoped);
    }

    [Fact]
    public async Task A_job_sees_the_account_it_names_and_no_other_account_of_the_same_person()
    {
        var victim = await CreateVictimAsync();
        var first = new AccountScope(victim.User.Scope.PrincipalId, victim.Account);
        var second = await LinkSecondAccountAsync(victim.User.Scope);

        await server.Services.InScopeAsync(null, async services =>
        {
            var dataScope = services.GetRequiredService<DataScope>();
            dataScope.Bind(new SystemScope(first));
            var counts = await CountRowsAsync(services);
            Assert.Equal([1, 1, 2, 1, 6, 6, 1], counts);
            Assert.Empty(await services.GetRequiredService<IFolderRepository>().ListAsync(victim.User.Scope, [second.AccountId], _token));

            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            var changes = services.GetRequiredService<IChangeScopeRepository>();
            Assert.True(await changes.AdvanceAsync(first, StateTypes.Folder, _token) > 0);
            await Assert.ThrowsAsync<ResourceNotFoundException>(() => changes.AdvanceAsync(second, StateTypes.Folder, _token));
            Assert.Throws<InvalidOperationException>(() => dataScope.Bind(victim.User.Scope));
        });

        // The signed-in person sees both.
        var all = await server.Services.InScopeAsync(victim.User.Scope, CountRowsAsync);
        Assert.Equal([1, 2, 3, 1, 7, 7, 1], all);
    }

    [Fact]
    public async Task A_statement_without_an_owner_fails_the_suite()
    {
        await server.Services.InScopeAsync(null, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => database.Folders.IgnoreQueryFilters().CountAsync(_token));
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Sessions.IgnoreQueryFilters().ExecuteDeleteAsync(_token));
        });
    }

    [Theory]
    [InlineData("SELECT f.name FROM cache.folder AS f WHERE f.id = @id", "folder")]
    [InlineData("SELECT f.name FROM cache.folder AS f JOIN core.container AS c ON f.account_id = c.account_id", "any table")]
    [InlineData("UPDATE core.user_settings SET schema_version = 2", "user_settings")]
    [InlineData("DELETE FROM auth.session AS s WHERE s.ended_at < @now", "session")]
    [InlineData("INSERT INTO core.account (id, address) VALUES (@a, @b)", "account")]
    [InlineData("INSERT INTO core.account (id, principal_id) VALUES (@a, @b);\nUPDATE core.principal SET subject = @c", "principal")]
    [InlineData("SELECT f.name FROM cache.folder AS f WHERE f.account_id = ANY (@ids)", null)]
    [InlineData("UPDATE core.principal SET subject = @c WHERE id = @d", null)]
    [InlineData("-- unscoped: a reason\n\nSELECT s.id FROM auth.session AS s", null)]
    [InlineData("CREATE TABLE core.thing (id uuid REFERENCES core.principal (id))", null)]
    public void The_statement_check_recognises_a_missing_owner(string sql, string? table) =>
        Assert.Equal(table, OwnerConditionInterceptor.FindViolation(sql));

    private async Task<Victim> CreateVictimAsync()
    {
        var user = await TestUser.SignInAsync(server);
        return await server.Services.InScopeAsync(user.Scope, async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(user.Scope, _token));
            var folders = await services.GetRequiredService<IFolderRepository>().ListAsync(user.Scope, [account.Id], _token);
            var session = Assert.Single(await services.GetRequiredService<ISessionRepository>().ListActiveAsync(user.Scope, _token));
            await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
            services.GetRequiredService<IAppPasswordRepository>().Add(new($"grant-{account.Id.Value}", account.Scope, [1, 2, 3], Now));
            await transaction.CommitAsync(_token);
            return new Victim(user, account.Id, folders[0].Id, session.Id);
        });
    }

    private Task<AccountScope> LinkSecondAccountAsync(PrincipalScope scope) => server.Services.InScopeAsync(scope, async services =>
    {
        await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
        var account = new AccountDto(AccountId.New(), scope.PrincipalId, "other", "imap", "me", "me@other.test", null, IsPrimary: false, Now);
        services.GetRequiredService<IAccountRepository>().Add(account);
        services.GetRequiredService<IChangeScopeRepository>().Add(account.Scope);
        services.GetRequiredService<IFolderRepository>().Add(
            account.Scope, new(FolderId.New(), "INBOX", "Inbox", "inbox", SortOrder: 0, new(1, 1), Now), change: 1);
        await transaction.CommitAsync(_token);
        return account.Scope;
    });

    private async Task<int[]> CountRowsAsync(IServiceProvider services)
    {
        // Deliberately without any condition: this is the mistake the filters have to catch.
        var database = services.GetRequiredService<CowlookDbContext>();
        return
        [
            await database.Principals.CountAsync(_token), await database.Accounts.CountAsync(_token),
            await database.ChangeScopes.CountAsync(_token), await database.UserSettings.CountAsync(_token),
            await database.Containers.CountAsync(_token), await database.Folders.CountAsync(_token),
            await database.Sessions.CountAsync(_token)
        ];
    }

    private Task<string> SnapshotAsync(PrincipalScope scope) => server.Services.InScopeAsync(scope, async services =>
    {
        var database = services.GetRequiredService<CowlookDbContext>();
        return JsonSerializer.Serialize(new object[]
        {
            await database.Principals.AsNoTracking().ToListAsync(_token),
            await database.Accounts.AsNoTracking().ToListAsync(_token),
            await database.ChangeScopes.AsNoTracking().OrderBy(row => row.ScopeId).ToListAsync(_token),
            await database.UserSettings.AsNoTracking().ToListAsync(_token),
            await database.Folders.AsNoTracking().OrderBy(row => row.Id).ToListAsync(_token),
            await database.Sessions.AsNoTracking().ToListAsync(_token),
            await database.AppPasswords.AsNoTracking().ToListAsync(_token)
        });
    });

    private static async Task<object?> RunAsync(Task command)
    {
        await command;
        return null;
    }

    private async Task<object?> CommitAsync(IServiceProvider services, Func<Task> command)
    {
        await using var transaction = await services.GetRequiredService<IUnitOfWork>().BeginAsync(_token);
        await command();
        await transaction.CommitAsync(_token);
        return null;
    }
}
