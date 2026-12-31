using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Persistence.Repositories;
using Cowlook.Server.Services;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Mail;
using Cowlook.Server.Services.Operations;
using Cowlook.Server.Services.Sync;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>What cowlook forgets, when, and that nothing of it is left (architecture/06, section 9; 12, section 7.10).</summary>
public sealed class RetentionTests(CowlookServer server) : IAsyncLifetime
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestClock _clock = new();
    private WebApplicationFactory<Program> _host = null!;
    private string _database = "";

    private string Root => Path.Combine(server.DirectoryOf(_database), "data");

    public async ValueTask InitializeAsync()
    {
        _database = await server.CreateDatabaseAsync();
        _host = server.StartAnother(_database, _clock);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_mailbox_nobody_uses_loses_the_cache_and_keeps_what_only_cowlook_has()
    {
        var user = await TestUser.SignInAsync(_host, MailServer.Letter("First"), MailServer.Letter("Second"));
        var draft = await WriteAsync(user);
        await OpenMessagesAsync(user);
        Assert.Equal(2, Files("cache").Length);
        var before = await TokensAsync(user);

        // Shortly before the time is over nothing happens, and somebody else came back in between.
        _clock.Advance(TimeSpan.FromDays(29));
        var present = await TestUser.SignInAsync(_host, MailServer.Letter("Third"));
        await RunAsync();
        Assert.Equal(2, await CountMessagesAsync(user));
        _clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        await RunAsync();
        Assert.Equal((0, 1), (await CountMessagesAsync(user), await CountMessagesAsync(present)));
        Assert.Empty(Files("cache"));
        Assert.Equal(0, await CountAsync("cache", user));
        Assert.Single(await AuditAsync(), line => (line.Name, line.Reason, line.AccountId) == (AuditEvents.DataPurged, AccountCleaner.Unused, user.Account.AccountId.Value));
        Assert.NotEqual(before, await TokensAsync(user));

        // The access was given back, because the visits in the background would fetch everything again. The draft and its file stay.
        Assert.Null(await _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<Core.Credentials.IBackEndCredentialProvider>().FindAsync(user.Account, _token)));
        Assert.Equal(draft.Attachments[0].Id.ToString("N"), Path.GetFileName(Assert.Single(Files("files"))));

        // Something in the background, such as the copy of the draft, has just tried without the access. Whoever signs in does not wait for that.
        await Assert.ThrowsAnyAsync<Exception>(() => user.SynchronizeAsync(_host));
        var back = await SignInAsync(user);
        await back.SynchronizeAsync(_host);
        Assert.Equal(2, await CountMessagesAsync(user));
        using var browser = back.OpenBrowser(_host);
        Assert.Equal(draft.Html, (await browser.GetFromJsonAsync($"api/v1/drafts/{draft.Id}", CowlookJsonContext.Default.Draft, _token))!.Html);
    }

    [Fact]
    public async Task The_password_of_an_added_mailbox_is_forgotten_when_its_owner_stays_away()
    {
        var user = await TestUser.SignInAsync(_host);
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "partner", $"{Guid.NewGuid():N}@example.test", MailServer.Password);
        using (var browser = user.OpenBrowser(_host))
        using (var response = await browser.PostAsJsonAsync("api/v1/accounts", request, CowlookJsonContext.Default.AccountLinkRequest, _token))
        {
            response.EnsureSuccessStatusCode();
        }

        // It has something in the cache, or nobody would look at it.
        for (var attempt = 0; attempt < 100 && await CountPasswordsAsync(folders: true) == 0; attempt++)
        {
            await Task.Delay(100, _token);
        }

        _clock.Advance(TimeSpan.FromDays(29));
        await RunAsync();
        Assert.Equal(1, await CountPasswordsAsync());
        _clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1));
        await RunAsync();
        Assert.Equal(0, await CountPasswordsAsync());

        // The mailbox itself is still in the list, and asks for its password.
        var back = await SignInAsync(user);
        using var again = back.OpenBrowser(_host);
        var added = (await again.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, _token))!.Items.Single(account => !account.IsPrimary);
        Assert.Equal((request.Id, "attentionRequired", "credential-missing"), (added.Id, added.Connection.State, added.Connection.Reason));

        Task<int> CountPasswordsAsync(bool folders = false) => _host.Services.InScopeAsync(user.Scope, services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            return folders ? database.Folders.CountAsync(folder => folder.AccountId == request.Id, _token) : database.AccountCredentials.CountAsync(_token);
        });
    }

    [Fact]
    public async Task A_person_who_is_removed_leaves_no_row_and_no_file()
    {
        var user = await TestUser.SignInAsync(_host, MailServer.Letter("First"));
        var other = await TestUser.SignInAsync(_host, MailServer.Letter("Second"));
        foreach (var person in new[] { user, other })
        {
            await OpenMessagesAsync(person);
            var draft = await WriteAsync(person);
            using var browser = person.OpenBrowser(_host);
            using var sent = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 60), CowlookJsonContext.Default.SendRequest, _token);
            var operation = (await sent.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!;
            await File.WriteAllTextAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "spool")).FullName, $"{operation.Id:N}.eml"), "On its way", _token);
        }

        Assert.All(["cache", "files", "spool"], name => Assert.Equal(2, Files(name).Length));
        Assert.Equal(1, await _host.Services.GetRequiredService<OperatorService>().PurgeAsync(user.Address.ToUpperInvariant(), withUserData: true, _token));
        Assert.All(["cache", "files", "spool"], name => Assert.Single(Files(name)));
        await Assert.AllAsync(["core", "cache", "auth"], async schema => Assert.Equal(0, await CountAsync(schema, user)));
        await Assert.AllAsync(["core", "cache", "auth"], async schema => Assert.NotEqual(0, await CountAsync(schema, other)));
        using var signedOut = user.OpenBrowser(_host);
        using var refused = await signedOut.GetAsync("api/v1/session", _token);
        await refused.AssertProblemAsync(401, ProblemCodes.Unauthenticated);
        Assert.Contains(await AuditAsync(), line => (line.Name, line.PrincipalId) == (AuditEvents.PrincipalRemoved, user.Scope.PrincipalId.Value));
    }

    [Fact]
    public async Task A_purge_while_the_mailbox_is_read_leaves_nothing_of_the_old_state()
    {
        var user = await TestUser.SignInAsync(_host, [.. Enumerable.Range(1, 200).Select(number => MailServer.Letter($"Letter {number}"))]);
        var old = await _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).ToArrayAsync(_token));
        var engine = _host.Services.GetRequiredService<IMailboxEngine>();
        for (var round = 0; round < 3; round++)
        {
            var purge = _host.Services.GetRequiredService<AccountCleaner>().PurgeAsync(user.Account, "test", _token);
            while (!purge.IsCompleted)
            {
                engine.RequestSync(user.Account);
                await Task.Delay(5, _token);
            }

            await purge;
        }

        await engine.DropAsync(user.Account);
        var left = await _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).ToArrayAsync(_token));
        Assert.Empty(left.Intersect(old));
        await user.SynchronizeAsync(_host);
        Assert.Equal(200, await CountMessagesAsync(user));
    }

    [Fact]
    public async Task Files_that_no_row_names_disappear_and_new_ones_get_the_time_to_be_named()
    {
        var user = await TestUser.SignInAsync(_host, MailServer.Letter("First"));
        await OpenMessagesAsync(user);
        await WriteAsync(user);
        var account = user.Account.AccountId.Value.ToString("N");
        string[] known = [.. Files("cache"), .. Files("files")];
        string[] orphans =
        [
            Put($"cache/messages/{account}/{Guid.NewGuid():N}.eml"), Put($"cache/messages/{Guid.NewGuid():N}/{Guid.NewGuid():N}.eml"),
            Put($"cache/messages/{account}/{Guid.NewGuid():N}.eml.{Guid.NewGuid():N}"),
            Put($"files/{account}/{Guid.NewGuid():N}"), Put($"files/{Guid.NewGuid():N}/{Guid.NewGuid():N}"), Put($"spool/{Guid.NewGuid():N}.eml"), Put($"spool/{Guid.NewGuid():N}.tmp")
        ];
        var fresh = Put($"files/{account}/{Guid.NewGuid():N}", age: TimeSpan.FromHours(23));
        var foreign = Put("files/readme/notes.txt");
        Assert.Equal(orphans.Length, await _host.Services.GetRequiredService<FileSweeper>().SweepAsync(_token));
        Assert.Equal([.. known.Append(fresh).Append(foreign).Order(StringComparer.Ordinal)], [.. Files("cache").Concat(Files("files")).Concat(Files("spool")).Order(StringComparer.Ordinal)]);
    }

    [Fact]
    public async Task An_empty_database_does_not_delete_the_files_of_the_real_one()
    {
        var file = Put($"files/{Guid.NewGuid():N}/{Guid.NewGuid():N}");
        Assert.Equal(0, await _host.Services.GetRequiredService<FileSweeper>().SweepAsync(_token));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task A_full_disk_stops_the_cache_and_uploads_but_not_the_mail()
    {
        var user = await TestUser.SignInAsync(_host, MailServer.Letter("First"), MailServer.Letter("Second"));
        using var browser = user.OpenBrowser(_host);
        var ids = await _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).ToArrayAsync(_token));
        await browser.GetStringAsync($"api/v1/messages/{ids[0]}/body", _token);
        Assert.Single(Files("cache"));

        // Less than the ten gibibytes that should be free.
        var disk = (FakeDisk)_host.Services.GetRequiredService<IDiskSpace>();
        var monitor = _host.Services.GetRequiredService<StatusMonitor>();
        disk.FreeBytes = 9L << 30;
        await browser.GetStringAsync($"api/v1/messages/{ids[1]}/body", _token);
        Assert.Single(Files("cache"));
        await monitor.LookAsync(writesNumbers: true, _token);
        Assert.Equal(("degraded", "degraded"), (await browser.GetStringAsync("status", _token), await monitor.ReadReadinessAsync(_token)));
        _host.Services.GetRequiredService<MessageCache>().Sweep();
        Assert.Empty(Files("cache"));
        var draft = await WriteAsync(user);

        disk.FreeBytes = 4L << 30;
        using var refused = await browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=a.txt&inline=false", new ByteArrayContent([1]) { Headers = { ContentType = new("text/plain") } }, _token);
        await refused.AssertProblemAsync(507, ProblemCodes.StorageLow);
        Assert.NotEmpty(await browser.GetStringAsync($"api/v1/messages/{ids[0]}/body", _token));
        using var sent = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, _token);
        sent.EnsureSuccessStatusCode();
        for (var attempt = 0; attempt < 100 && server.Submission.Received.All(message => message.From != user.Address); attempt++)
        {
            await Task.Delay(100, _token);
        }

        Assert.Single(server.Submission.Received, message => message.From == user.Address);
        disk.FreeBytes = 100L << 30;
        await browser.GetStringAsync($"api/v1/messages/{ids[0]}/body", _token);
        Assert.Single(Files("cache"));
        await monitor.LookAsync(writesNumbers: false, _token);
        Assert.Equal("ok", await browser.GetStringAsync("status", _token));
    }

    [Fact]
    public async Task Ending_all_sessions_takes_the_access_away_and_brings_waiting_mail_back()
    {
        var user = await TestUser.SignInAsync(_host);
        using var browser = user.OpenBrowser(_host);
        var draft = await WriteAsync(user);
        using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 60), CowlookJsonContext.Default.SendRequest, _token);
        var waiting = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!;
        var operations = _host.Services.GetRequiredService<OperatorService>();
        Assert.Equal((0, 1), (await operations.EndSessionsAsync("nobody@example.test", _token), await operations.EndSessionsAsync(address: null, _token)));
        using var refused = await browser.GetAsync("api/v1/session", _token);
        Assert.Equal(SignInReasons.Operator, (await refused.AssertProblemAsync(401, ProblemCodes.Unauthenticated)).Reason);

        // Whoever signs in again before the worker has looked gives the access back, and the message leaves.
        for (var attempt = 0; attempt < 100 && await IsWaitingAsync(); attempt++)
        {
            await Task.Delay(100, _token);
        }

        using var again = (await SignInAsync(user)).OpenBrowser(_host);
        var item = (await again.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, _token))!.Items.Single(item => item.Id == waiting.Id);
        Assert.Equal((SendStates.Failed, ProblemCodes.AccessEnded), (item.State, item.Problem));
        Assert.Null((await again.GetFromJsonAsync($"api/v1/drafts/{draft.Id}", CowlookJsonContext.Default.Draft, _token))!.LockedBy);
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);

        Task<bool> IsWaitingAsync() => _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().SendOperations
            .AnyAsync(row => row.Id == waiting.Id && (row.State == SendStates.Scheduled || row.State == SendStates.Running), _token));
    }

    [Fact]
    public async Task Pictures_no_signature_shows_are_removed_after_two_days()
    {
        var user = await TestUser.SignInAsync(_host);
        using var browser = user.OpenBrowser(_host);
        var (used, unused) = (await AddAsync(), await AddAsync());
        using var stored = await browser.PutAsJsonAsync("api/v1/signatures", new(null, user.Account.AccountId.Value, "Work", $"<img src=\"{used}\">"), CowlookJsonContext.Default.SignatureRequest, _token);
        stored.EnsureSuccessStatusCode();
        await RunAsync();
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await AskAsync(used), await AskAsync(unused)));
        _clock.Advance(TimeSpan.FromDays(2) + TimeSpan.FromSeconds(1));
        await RunAsync();
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NotFound), (await AskAsync(used), await AskAsync(unused)));

        async Task<string> AddAsync()
        {
            using var file = new ByteArrayContent([.. "GIF89a"u8, .. new byte[20]]) { Headers = { ContentType = new("image/gif") } };
            using var added = await browser.PostAsync("api/v1/signatures/pictures?name=a.gif", file, _token);
            return (await added.Content.ReadFromJsonAsync(CowlookJsonContext.Default.DraftAttachment, _token))!.Url!;
        }

        async Task<HttpStatusCode> AskAsync(string address)
        {
            using var answer = await browser.GetAsync(address.TrimStart('/'), _token);
            return answer.StatusCode;
        }
    }

    [Fact]
    public async Task Sessions_that_ended_are_forgotten_with_the_audit_log()
    {
        var user = await TestUser.SignInAsync(_host);
        _clock.Advance(TimeSpan.FromDays(8));
        await SweepSessionsAsync();
        Assert.Equal(1, await CountSessionsAsync());
        _clock.Advance(TimeSpan.FromDays(180) + TimeSpan.FromSeconds(1));
        await SweepSessionsAsync();
        Assert.Equal(0, await CountSessionsAsync());

        Task<int> CountSessionsAsync() => _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Sessions.CountAsync(_token));
    }

    private Task SweepSessionsAsync() => _host.Services.GetServices<IHostedService>().OfType<SessionSweeper>().Single().SweepAsync(_token);

    /// <summary>One round of every clean-up, as an hour brings it.</summary>
    private async Task RunAsync()
    {
        await SweepSessionsAsync();
        await _host.Services.GetRequiredService<RetentionJob>().RunAsync(_token);
    }

    private async Task<Draft> WriteAsync(TestUser user)
    {
        using var browser = user.OpenBrowser(_host);
        using var created = await browser.PostAsJsonAsync("api/v1/drafts", new("new"), CowlookJsonContext.Default.DraftSeed, _token);
        var draft = (await created.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
        using var file = new ByteArrayContent([1, 2, 3]) { Headers = { ContentType = new("text/plain") } };
        using var uploaded = await browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=a.txt&inline=false", file, _token);
        uploaded.EnsureSuccessStatusCode();
        using var saved = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}",
            new(new(null, user.Address), [new(null, "ann@example.org")], [], [], "Mine", "<p>Mine</p>"), CowlookJsonContext.Default.DraftContent, _token);
        return (await saved.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
    }

    private async Task OpenMessagesAsync(TestUser user)
    {
        using var browser = user.OpenBrowser(_host);
        foreach (var id in await _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.Select(row => row.Id).ToArrayAsync(_token)))
        {
            await browser.GetStringAsync($"api/v1/messages/{id}/body", _token);
        }
    }

    private async Task<TestUser> SignInAsync(TestUser user) => user with
    {
        Secret = await _host.Services.InScopeAsync(null, async services => (await services.GetRequiredService<IMailboxSignInService>().SignInAsync(
            new(user.Address, DisplayName: null, "test", $"development-{user.Address}", MailServer.Password), new("test", IsSharedComputer: false), _token)).Secret)
    };

    /// <summary>Without drafts, because the server puts them into the mailbox at a time of its own.</summary>
    private Task<int> CountMessagesAsync(TestUser user) =>
        _host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<CowlookDbContext>().Messages.CountAsync(message => !message.IsDraft, _token));

    private Task<string> TokensAsync(TestUser user) => _host.Services.InScopeAsync(user.Scope, async services =>
        string.Join(' ', (await services.GetRequiredService<IStateService>().GetAsync(user.Scope, _token)).Accounts[user.Account.AccountId.Value].Values));

    private Task<Persistence.Entities.AuditEventEntity[]> AuditAsync() =>
        _host.Services.InScopeAsync(null, services => services.GetRequiredService<CowlookDbContext>().AuditEvents.ToArrayAsync(_token));

    /// <summary>Rows of a person in every table of a schema. The catalogue names the tables, so a new one is not forgotten.</summary>
    private async Task<long> CountAsync(string schema, TestUser user)
    {
        var (connectionString, password) = server.GetAccess(_database);
        await using var connection = new NpgsqlConnection($"{connectionString};Password={password};Pooling=false");
        await connection.OpenAsync(_token);
        var tables = new List<(string Table, string Column)>();
        await using (var catalogue = new NpgsqlCommand("""
            SELECT table_name, min(column_name) FROM information_schema.columns
            WHERE table_schema = $1 AND (column_name IN ('account_id', 'principal_id') OR (table_name = 'principal' AND column_name = 'id')) GROUP BY table_name
            """, connection) { Parameters = { new() { Value = schema } } })
        await using (var reader = await catalogue.ExecuteReaderAsync(_token))
        {
            while (await reader.ReadAsync(_token))
            {
                tables.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        Assert.NotEmpty(tables);
        long total = 0;
        foreach (var (table, column) in tables)
        {
            await using var count = new NpgsqlCommand($"SELECT count(*) FROM {schema}.{table} WHERE {column} IN ($1, $2)", connection)
            {
                Parameters = { new() { Value = user.Scope.PrincipalId.Value }, new() { Value = user.Account.AccountId.Value } }
            };
            total += (long)(await count.ExecuteScalarAsync(_token))!;
        }

        return total;
    }

    private string[] Files(string directory) => Directory.Exists(Path.Combine(Root, directory))
        ? Directory.GetFiles(Path.Combine(Root, directory), "*", SearchOption.AllDirectories) : [];

    private string Put(string path, TimeSpan? age = null)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "Somebody's");
        File.SetLastWriteTimeUtc(file, (_clock.GetUtcNow() - (age ?? TimeSpan.FromHours(25))).UtcDateTime);
        return file;
    }
}
