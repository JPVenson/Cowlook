using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Repositories;
using Cowlook.Persistence;
using Cowlook.Server.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The rehearsal of architecture/12, section 7.7: an installation is saved with <c>deploy/backup</c> while it runs, everything is lost,
/// and another one goes on with what was saved.
/// </summary>
public sealed class BackupTests(CowlookServer server)
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_restore_brings_back_what_only_cowlook_has_and_sends_nothing()
    {
        var (first, second) = (await server.CreateDatabaseAsync(), await server.CreateDatabaseAsync());
        var tools = $"/tmp/{first}";
        await server.Postgres.CopyAsync(new DirectoryInfo(Path.Combine(RepositoryRoot(), "deploy", "backup")), $"{tools}/bin/", ct: _token);
        TestUser user;
        Draft draft;
        OutboxItem waiting;
        string set;
        await using (var installation = server.StartAnother(first))
        {
            user = await TestUser.SignInAsync(installation, MailServer.Letter("First"), MailServer.Letter("Second"));
            using var browser = user.OpenBrowser(installation);
            using var changed = await browser.PatchAsync("api/v1/settings", HttpAssertions.Json("""{"general":{"language":"de"}}"""), _token);
            changed.EnsureSuccessStatusCode();
            draft = await WriteAsync(browser, user);
            var sent = await WriteAsync(browser, user);
            using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{sent.Id}/actions/send", new(sent.Etag, 60), CowlookJsonContext.Default.SendRequest, _token);
            waiting = (await response.Content.ReadFromJsonAsync(CowlookJsonContext.Default.OutboxItem, _token))!;
            var root = server.DirectoryOf(first);
            Directory.CreateDirectory(Path.Combine(root, "keys"));
            await File.WriteAllTextAsync(Path.Combine(root, "keys", "key-1.xml"), "<key/>", _token);
            await File.WriteAllTextAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "data", "spool")).FullName, "half.tmp"), "half", _token);
            await UploadDirectoryAsync(root, $"{tools}/old");

            // The server is still running.
            set = (await RunAsync(0, first, $"{tools}/old", "bash", $"{tools}/bin/cowlook-backup", "--with-installation")).Trim();
        }

        Assert.Matches($"^{tools}/old/backup/[0-9]{{8}}T[0-9]{{6}}Z$", set);
        Assert.Equal(["SHA256SUMS", "database.dump", "files.tar", "installation.tar", "manifest.json"],
            (await ExecuteAsync("ls", set)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("half.tmp", await ExecuteAsync("tar", "tf", $"{set}/files.tar"), StringComparison.Ordinal);
        var content = await ExecuteAsync("pg_restore", "--list", $"{set}/database.dump");
        Assert.Contains("TABLE DATA core draft ", content, StringComparison.Ordinal);
        Assert.DoesNotContain("TABLE DATA auth", content, StringComparison.Ordinal);
        Assert.DoesNotContain("TABLE DATA cache", content, StringComparison.Ordinal);

        // A new machine: an empty database, an empty disk.
        await ExecuteAsync("mkdir", $"{tools}/new");
        await RunAsync(0, second, $"{tools}/new", "bash", $"{tools}/bin/cowlook-restore", "--installation", set);
        Assert.Equal("<key/>", await ExecuteAsync("cat", $"{tools}/new/keys/key-1.xml"));
        Assert.Contains("no tables", await RunAsync(1, second, $"{tools}/new", "bash", $"{tools}/bin/cowlook-restore", set), StringComparison.Ordinal);
        using var operations = new OperatorProcess(server, second, server.DirectoryOf(second));
        Assert.Equal(0, (await operations.RunAsync("migrate")).ExitCode);
        await RunAsync(0, second, $"{tools}/new", "bash", $"{tools}/bin/cowlook-restore", set);
        Assert.Contains("not empty", await RunAsync(1, second, $"{tools}/new", "bash", $"{tools}/bin/cowlook-restore", set), StringComparison.Ordinal);
        await DownloadFilesAsync($"{tools}/new", server.DirectoryOf(second));
        var (code, text) = await operations.RunAsync("restore-finalize");
        Assert.True(code == 0 && text.Contains("1 messages wait", StringComparison.Ordinal), text);

        await using var restored = server.StartAnother(second);
        using (var old = user.OpenBrowser(restored))
        {
            // Sessions are not saved, so everybody signs in again.
            using var refused = await old.GetAsync("api/v1/session", _token);
            await refused.AssertProblemAsync(401, ProblemCodes.Unauthenticated);
        }

        var back = user with { Secret = await SignInAsync(restored, user) };
        await back.SynchronizeAsync(restored);
        using var later = back.OpenBrowser(restored);
        Assert.Equal("de", (await later.GetFromJsonAsync("api/v1/settings", CowlookJsonContext.Default.SettingsDocument, _token))!.Values.General.Language);
        var kept = (await later.GetFromJsonAsync($"api/v1/drafts/{draft.Id}", CowlookJsonContext.Default.Draft, _token))!;
        Assert.Equal((draft.Html, draft.Subject), (kept.Html, kept.Subject));
        var file = Path.Combine(server.DirectoryOf(second), "data", "files", $"{user.Account.AccountId.Value:N}", $"{Assert.Single(kept.Attachments).Id:N}");
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(file, _token));
        var held = (await later.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, _token))!.Items.Single(item => item.Id == waiting.Id);
        Assert.Equal(SendStates.Unknown, held.State);
        await restored.Services.InScopeAsync(user.Scope, async services =>
        {
            var database = services.GetRequiredService<CowlookDbContext>();
            Assert.Equal(2, await database.Messages.CountAsync(_token));
            Assert.Contains(await database.AuditEvents.Select(line => line.Name).ToArrayAsync(_token), name => name == AuditEvents.RestoreFinalized);
        });
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
    }

    [Fact]
    public async Task A_damaged_or_unfinished_set_is_refused_and_old_sets_make_room()
    {
        var database = await server.CreateDatabaseAsync();
        using var operations = new OperatorProcess(server, database, server.DirectoryOf(database));
        Assert.Equal(0, (await operations.RunAsync("migrate")).ExitCode);
        var root = $"/tmp/{database}";
        await server.Postgres.CopyAsync(new DirectoryInfo(Path.Combine(RepositoryRoot(), "deploy", "backup")), $"{root}/bin/", ct: _token);
        await UploadDirectoryAsync(server.DirectoryOf(database), root);
        foreach (var old in new[] { "20260101T000000Z", "20260102T000000Z", "20260103T000000Z", ".20260104T000000Z", "keep-me" })
        {
            await ExecuteAsync("mkdir", "-p", $"{root}/backup/{old}");
        }

        var set = (await RunAsync(0, database, root, "bash", $"{root}/bin/cowlook-backup")).Trim();
        Assert.Equal(["20260102T000000Z", "20260103T000000Z", set.Split('/')[^1], "keep-me"],
            (await ExecuteAsync("ls", "-A", $"{root}/backup")).Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
        await RunAsync(1, database, root, "bash", $"{root}/bin/cowlook-restore", $"{root}/backup/20260103T000000Z");
        await RunAsync(1, database, root, "bash", $"{root}/bin/cowlook-restore", "--installation", set);
        await ExecuteAsync("bash", "-c", $"echo x >> {set}/database.dump");
        Assert.Contains("damaged", await RunAsync(1, database, root, "bash", $"{root}/bin/cowlook-restore", set), StringComparison.Ordinal);
        Assert.Contains("Nothing was saved", await RunAsync(1, database, root, "env", "COWLOOK_BACKUP_MIN_FREE_MIB=999999999", "bash", $"{root}/bin/cowlook-backup"), StringComparison.Ordinal);
    }

    private async Task<Draft> WriteAsync(HttpClient browser, TestUser user)
    {
        using var created = await browser.PostAsJsonAsync("api/v1/drafts", new("new"), CowlookJsonContext.Default.DraftSeed, _token);
        var draft = (await created.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
        using var file = new ByteArrayContent([1, 2, 3]) { Headers = { ContentType = new("text/plain") } };
        using var uploaded = await browser.PostAsync($"api/v1/drafts/{draft.Id}/attachments?name=a.txt&inline=false", file, _token);
        uploaded.EnsureSuccessStatusCode();
        using var saved = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}",
            new(new(null, user.Address), [new(null, "ann@example.org")], [], [], "Mine", "<p>Mine</p>"), CowlookJsonContext.Default.DraftContent, _token);
        return (await saved.Content.ReadFromJsonAsync(CowlookJsonContext.Default.Draft, _token))!;
    }

    private async Task<string> SignInAsync(WebApplicationFactory<Program> host, TestUser user) => await host.Services.InScopeAsync(null, async services =>
        (await services.GetRequiredService<IMailboxSignInService>().SignInAsync(
            new(user.Address, DisplayName: null, "test", $"development-{user.Address}", MailServer.Password), new("test", IsSharedComputer: false), _token)).Secret);

    /// <summary>Runs one of the scripts beside the tools of PostgreSQL.</summary>
    private async Task<string> RunAsync(int expectedCode, string database, string root, params string[] command)
    {
        var (_, password) = server.GetAccess(database);
        await ExecuteAsync("bash", "-c", $"mkdir -p {root}/secrets && echo {password} > {root}/secrets/db.password");
        var result = await server.Postgres.ExecAsync(["env", $"COWLOOK_ROOT_DIRECTORY={root}", "PGHOST=localhost", $"PGDATABASE={database}", "PGUSER=cowlook",
            "COWLOOK_BACKUP_KEEP=3", "COWLOOK_BACKUP_MIN_FREE_MIB=1", .. command], _token);
        Assert.True(result.ExitCode == expectedCode, $"{string.Join(' ', command)} ended with {result.ExitCode}: {result.Stdout}{result.Stderr}");
        return expectedCode == 0 ? result.Stdout : result.Stderr;
    }

    private async Task<string> ExecuteAsync(params string[] command)
    {
        var result = await server.Postgres.ExecAsync(command, _token);
        Assert.True(result.ExitCode == 0, $"{string.Join(' ', command)} ended with {result.ExitCode}: {result.Stderr}");
        return result.Stdout;
    }

    private async Task UploadDirectoryAsync(string source, string target)
    {
        await ExecuteAsync("mkdir", "-p", target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            await server.Postgres.CopyAsync(await File.ReadAllBytesAsync(file, _token), $"{target}/{Path.GetRelativePath(source, file)}", ct: _token);
        }
    }

    private async Task DownloadFilesAsync(string source, string target)
    {
        foreach (var file in (await ExecuteAsync("find", $"{source}/data/files", $"{source}/data/spool", "-type", "f")).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var path = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, await server.Postgres.ReadFileAsync(file, _token), _token);
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Cowlook.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The repository was not found.");
        }

        return directory.FullName;
    }
}
