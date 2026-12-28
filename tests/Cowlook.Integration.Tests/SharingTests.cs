using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Persistence;
using Cowlook.Server.Services.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Mail folders that several people use, with a real Dovecot. Calendars are shared by SOGo, which the tests against mailcow look at.</summary>
public sealed class SharingTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_folder_is_shared_with_a_colleague_and_taken_back()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var (owner, colleague) = (await TestUser.SignInAsync(host, MailServer.Letter("For both")), await TestUser.SignInAsync(host));
        using var browser = owner.OpenBrowser(host);
        using var other = colleague.OpenBrowser(host);
        var inbox = (await FoldersAsync(browser)).Single(folder => folder.Role == "inbox");
        var wasRead = false;
        Assert.Empty((await GetAsync(browser, inbox)).Items);
        Assert.DoesNotContain(await FoldersAsync(other), folder => folder.IsShared);

        // Written as people write it.
        var shares = await PutAsync(browser, inbox, $" {colleague.Address.ToUpperInvariant()} ", FolderRightNames.Reader);
        Assert.Equal((colleague.Address, "person"), Assert.Single(shares.Items) is var share ? (share.Person, share.Kind) : default);
        Assert.Equal(FolderRightNames.Reader, share.Rights);

        // The connection of the colleague is older than the share, and Dovecot would not tell them for an hour.
        await FollowAsync(isShared: true);
        var seen = Assert.Single(await FoldersAsync(other), folder => folder is { IsShared: true, IsSelectable: true });
        Assert.Equal((owner.Address, 1), (seen.Name, seen.Total)); // mailcow calls it INBOX, below the address.
        Assert.Equal((true, false, false, false), (seen.CanMarkRead, seen.CanFlag, seen.CanInsert, seen.CanDelete));
        Assert.All((await FoldersAsync(other)).Where(folder => !folder.IsShared), folder => Assert.True(folder is { CanMarkRead: true, CanFlag: true, CanInsert: true, CanDelete: true }));

        // A folder of somebody else is read as soon as somebody opens it.
        MessageWindow window;
        for (var attempt = 0; ; attempt++)
        {
            using var response = await other.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([seen.Id])), Contract.MessageQuery, _token);
            window = (await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!;
            if (window.Items.Count != 0 || attempt == 100)
            {
                break;
            }

            await Task.Delay(100, _token);
        }

        Assert.Equal("For both", Assert.Single(window.Items).Message!.Subject);

        // Reading is not writing, and a colleague cannot give away what is not theirs.
        using var refused = await other.PostAsync($"api/v1/folders/{seen.Id}/actions/empty", null, _token);
        Assert.False(refused.IsSuccessStatusCode);
        using var foreign = await other.PutAsJsonAsync($"api/v1/folders/{seen.Id}/shares", new(owner.Address, FolderRightNames.All), Contract.FolderShareRequest, _token);
        await foreign.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        Assert.Equal(1, (await FoldersAsync(browser)).Single(folder => folder.Id == inbox.Id).Total);

        // Other rights take the place of the old ones.
        shares = await PutAsync(browser, inbox, colleague.Address, FolderRightNames.Editor);
        Assert.Equal(FolderRightNames.Editor, Assert.Single(shares.Items).Rights);
        clock.Advance(TimeSpan.FromMinutes(5));
        await FollowAsync(isShared: true);
        Assert.True((await FoldersAsync(other)).Single(folder => folder.Id == seen.Id) is { CanFlag: true, CanInsert: true, CanDelete: true });
        Assert.Empty((await DeleteAsync(browser, inbox, colleague.Address)).Items);
        Assert.Empty((await DeleteAsync(browser, inbox, colleague.Address)).Items);
        await FollowAsync(isShared: false);
        Assert.Equal([$"folder.shared {colleague.Address}: see, read, keepSeen; INBOX", $"folder.shared {colleague.Address}: see, read, keepSeen, flag, insert, delete, expunge; INBOX",
            $"folder.unshared {colleague.Address}; INBOX", $"folder.unshared {colleague.Address}; INBOX"], await AuditAsync(host.Services, owner));

        async Task FollowAsync(bool isShared)
        {
            if (isShared)
            {
                // Whoever looks for it gets it at once.
                using var refreshed = await other.PostAsync($"api/v1/accounts/{colleague.Account.AccountId.Value}/actions/sync", null, _token);
                refreshed.EnsureSuccessStatusCode();
            }
            else
            {
                clock.Advance(TimeSpan.FromMinutes(5));
                host.Services.GetRequiredService<IMailboxEngine>().RequestSync(colleague.Account);
            }

            for (var attempt = 0; attempt < 100 && (await FoldersAsync(other)).Any(folder => folder is { IsShared: true, IsSelectable: true, Total: 1 } && (folder.CanFlag || !wasRead)) != isShared; attempt++)
            {
                await Task.Delay(100, _token);
            }

            wasRead = isShared;
            Assert.Equal(isShared, (await FoldersAsync(other)).Any(folder => folder is { IsShared: true, IsSelectable: true }));
        }
    }

    [Fact]
    public async Task A_folder_with_all_below_it_or_the_whole_mailbox_is_shared_at_once()
    {
        var owner = await TestUser.SignInAsync(server);
        using var browser = owner.OpenBrowser(server);
        var top = await CreateAsync("Projects", null);
        var below = await CreateAsync("Harbour", top.Id);
        var sibling = await CreateAsync("Projects 2", null);
        const string Person = "somebody@example.test";

        await PutAsync(browser, top, Person, FolderRightNames.Editor, "below");
        Assert.Equal((1, 1, 0), await CountAsync());
        await DeleteAsync(browser, top, Person);
        Assert.Equal((0, 1, 0), await CountAsync());

        var folders = await FoldersAsync(browser);
        await PutAsync(browser, folders.Single(folder => folder.Role == "inbox"), Person, FolderRightNames.All, "mailbox");
        Assert.All(folders.Where(folder => folder.IsSelectable && folder.Role != "snoozed"), folder => Assert.Equal(FolderRightNames.All, Assert.Single(GetAsync(browser, folder).Result.Items).Rights));
        await DeleteAsync(browser, sibling, Person, "mailbox");
        Assert.Equal((0, 0, 0), await CountAsync());

        async Task<FolderSummary> CreateAsync(string name, Guid? parent)
        {
            using var response = await browser.PostAsJsonAsync("api/v1/folders", new(owner.Account.AccountId.Value, parent, name), Contract.FolderCreateRequest, _token);
            return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync(Contract.FolderSummary, _token))!;
        }

        async Task<(int, int, int)> CountAsync() => ((await GetAsync(browser, top)).Items.Count, (await GetAsync(browser, below)).Items.Count, (await GetAsync(browser, sibling)).Items.Count);
    }

    [Fact]
    public async Task What_makes_no_sense_is_refused_and_changes_nothing()
    {
        var owner = await TestUser.SignInAsync(server);
        using var browser = owner.OpenBrowser(server);
        var inbox = (await FoldersAsync(browser)).Single(folder => folder.Role == "inbox");
        foreach (var (person, pointer) in new[] { ("anyone", "/person"), ("no address", "/person"), (owner.Address, "/person"), ("a@b@example.test", "/person") })
        {
            using var response = await browser.PutAsJsonAsync(Route(inbox), new(person, FolderRightNames.Reader), Contract.FolderShareRequest, _token);
            Assert.Equal([pointer], (await response.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
        }

        foreach (var body in new[]
        {
            """{"person":"x@example.test","rights":[]}""", """{"person":"x@example.test","rights":["fly"]}""", """{"person":"x@example.test","rights":["read"],"scope":"world"}""", """{"rights":["read"]}"""
        })
        {
            using var response = await browser.PutAsync(Route(inbox), HttpAssertions.Json(body), _token);
            await response.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        }

        using var own = await browser.DeleteAsync($"{Route(inbox)}?person={Uri.EscapeDataString(owner.Address)}", _token);
        await own.AssertProblemAsync(400, ProblemCodes.ValidationFailed);
        Assert.Empty((await GetAsync(browser, inbox)).Items);

        // Radicale lets nobody share, so the client does not offer it and the server says why it does not work.
        var calendars = (await browser.GetFromJsonAsync("api/v1/calendars", Contract.CalendarListResponse, _token))!;
        Assert.All(calendars.Items, calendar => Assert.False(calendar.CanShare || calendar.CanLeave));
        Assert.All(calendars.Accounts, account => Assert.False(account.CanOpenShared));
        using var offered = await browser.GetAsync($"api/v1/shared-calendars?accountId={owner.Account.AccountId.Value}&owner=x%40example.test", _token);
        await offered.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        using var books = await browser.GetAsync($"api/v1/shared-address-books?accountId={owner.Account.AccountId.Value}&owner=x%40example.test", _token);
        await books.AssertProblemAsync(422, ProblemCodes.UnsupportedByAccount);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"api/v1/shared-calendars?accountId={Guid.NewGuid()}&owner=x%40example.test", _token)).StatusCode);
    }

    private static string Route(FolderSummary folder) => $"api/v1/folders/{folder.Id}/shares";

    private async Task<IReadOnlyList<FolderSummary>> FoldersAsync(HttpClient browser) => (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items;

    private async Task<FolderShareList> GetAsync(HttpClient browser, FolderSummary folder) => (await browser.GetFromJsonAsync(Route(folder), Contract.FolderShareList, _token))!;

    private async Task<FolderShareList> PutAsync(HttpClient browser, FolderSummary folder, string person, IReadOnlyList<string> rights, string scope = "folder")
    {
        using var response = await browser.PutAsJsonAsync(Route(folder), new(person, rights, scope), Contract.FolderShareRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.FolderShareList, _token))!;
    }

    private async Task<FolderShareList> DeleteAsync(HttpClient browser, FolderSummary folder, string person, string scope = "folder")
    {
        using var response = await browser.DeleteAsync($"{Route(folder)}?person={Uri.EscapeDataString(person)}&scope={scope}", _token);
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync(Contract.FolderShareList, _token))!;
    }

    private Task<List<string>> AuditAsync(IServiceProvider host, TestUser user) => host.InScopeAsync(null, services => services.GetRequiredService<CowlookDbContext>().AuditEvents
        .Where(line => line.PrincipalId == user.Scope.PrincipalId.Value && line.Name.StartsWith("folder.")).OrderBy(line => line.Id).Select(line => line.Name + " " + line.Detail).ToListAsync(_token));
}
