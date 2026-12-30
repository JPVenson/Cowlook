using System.Net;
using System.Net.Http.Json;
using Cowlook.Contracts;
using Cowlook.Core.Mail;
using Cowlook.Server.Services.Mail;
using MailKit;
using MailKit.Search;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.ComposeCalls;

namespace Cowlook.Integration.Tests;

/// <summary>What the server clears away once a day, and who sends newsletters (specs/ui-02, section 8.15).</summary>
public sealed class CleanUpTests(CowlookServer server)
{
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Senders_of_newsletters_are_listed_with_what_they_have_sent()
    {
        var user = await TestUser.SignInAsync(server, News("First", "Coast <news@coast.example>"), News("Second", "Coast Weekly <News@coast.example>"), News("Offer", "shop@shop.example"), MailServer.Letter("No list"));
        await user.DeliverAsync(server, "Junk", News("Spam", "spam@spam.example"));
        await user.DeliverAsync(server, "Trash", News("Old", "news@coast.example"));
        using var browser = user.OpenBrowser(server);
        var senders = (await GetAsync(browser, $"accounts/{user.Account.AccountId.Value}/newsletters", Contract.NewsletterList)).Items;
        Assert.Equal([("news@coast.example", "Coast Weekly", 2, 2), ("shop@shop.example", null, 1, 1)], senders.Select(sender => (sender.Address, sender.Name, sender.Count, sender.UnreadCount)));
        Assert.Equal("Second", (await GetAsync(browser, $"messages/{senders[0].LatestId}/body", Contract.MessageBody)).Message.Summary.Subject);

        using var stranger = (await TestUser.SignInAsync(server)).OpenBrowser(server);
        using var refused = await stranger.GetAsync($"api/v1/accounts/{user.Account.AccountId.Value}/newsletters", _token);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Fact]
    public async Task Old_messages_go_and_what_somebody_wants_to_keep_stays()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var now = clock.GetUtcNow();
        var user = await TestUser.SignInAsync(host, At("Old", now.AddDays(-11)), At("Flagged", now.AddDays(-12)), At("Fresh", now.AddDays(-9)), At("Other", now.AddDays(-30), "ben@example.org.example"));
        using (var client = await server.Mail.OpenAsync(user.Address))
        {
            await client.Inbox.OpenAsync(FolderAccess.ReadWrite, _token);
            await client.Inbox.AddFlagsAsync((await client.Inbox.SearchAsync(SearchQuery.SubjectContains("Flagged"), _token))[0], MessageFlags.Flagged, silent: true, _token);
        }

        await user.SynchronizeAsync(host);
        using var browser = user.OpenBrowser(host);
        var inbox = await FindFolderAsync(browser, "inbox");
        var added = Assert.Single(await AddAsync(browser, user, new(inbox, "older", " Ben@Example.org ")));
        Assert.Equal(("ben@example.org", 10), (added.Sender, added.Days));
        Assert.Equal(1, (await WaitAsync(browser, user, added.Id)).Removed);
        Assert.Equal(["Flagged", "Fresh", "Other"], await SubjectsAsync(user, "INBOX"));
        Assert.Equal(["Old"], await SubjectsAsync(user, "Trash"));

        // The next time is a day later, and not before.
        clock.Advance(TimeSpan.FromHours(20));
        await user.DeliverAsync(host, "INBOX", At("Late", now.AddDays(-20)));
        await host.Services.GetRequiredService<CleanUpWorker>().RunAsync(_token);
        Assert.Contains("Late", await SubjectsAsync(user, "INBOX"));
        clock.Advance(TimeSpan.FromHours(4));
        await host.Services.GetRequiredService<CleanUpWorker>().RunAsync(_token);
        Assert.DoesNotContain("Late", await SubjectsAsync(user, "INBOX"));

        // The same again with other days takes its place, and what was deleted does nothing any more.
        added = Assert.Single(await AddAsync(browser, user, new(inbox, "older", "ben@example.org", Days: 5)));
        Assert.Equal(5, added.Days);
        await WaitAsync(browser, user, added.Id);
        using var deleted = await browser.DeleteAsync($"{PathOf(user)}/{added.Id}", _token);
        Assert.Empty((await deleted.Content.ReadFromJsonAsync(Contract.CleanUpList, _token))!.Items);
    }

    [Fact]
    public async Task Only_the_newest_message_of_a_sender_stays()
    {
        var user = await TestUser.SignInAsync(server, News("One", "news@coast.example"), News("Two", "news@coast.example"), News("Three", "news@coast.example"), MailServer.Letter("Letter"));
        using var browser = user.OpenBrowser(server);
        var added = Assert.Single(await AddAsync(browser, user, new(await FindFolderAsync(browser, "inbox"), "newest", "news@coast.example")));
        Assert.Equal(2, (await WaitAsync(browser, user, added.Id)).Removed);
        Assert.Equal(["Letter", "Three"], await SubjectsAsync(user, "INBOX"));
    }

    [Fact]
    public async Task In_the_trash_the_time_counts_since_a_message_was_thrown_away()
    {
        var clock = new TestClock();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), clock);
        var user = await TestUser.SignInAsync(host);
        await user.DeliverAsync(host, "Trash", At("Years old, deleted today", new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        using var browser = user.OpenBrowser(host);
        var added = Assert.Single(await AddAsync(browser, user, new(await FindFolderAsync(browser, "trash"), "older", Days: 30)));
        Assert.Equal(0, (await WaitAsync(browser, user, added.Id)).Removed);
        Assert.Single(await SubjectsAsync(user, "Trash"));
        clock.Advance(TimeSpan.FromDays(60));
        await user.SynchronizeAsync(host);
        await host.Services.GetRequiredService<CleanUpWorker>().RunAsync(_token);
        Assert.Empty(await SubjectsAsync(user, "Trash"));
    }

    [Fact]
    public async Task Not_everything_can_be_cleared_away()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (inbox, drafts, trash) = (await FindFolderAsync(browser, "inbox"), await FindFolderAsync(browser, "drafts"), await FindFolderAsync(browser, "trash"));
        foreach (var (request, status) in new (CleanUpRequest, HttpStatusCode)[]
        {
            (new(drafts, "older"), HttpStatusCode.BadRequest), (new(inbox, "newest"), HttpStatusCode.BadRequest), (new(trash, "older", "ben@example.org"), HttpStatusCode.BadRequest), (new(Guid.NewGuid(), "older"), HttpStatusCode.NotFound)
        })
        {
            using var refused = await browser.PostAsJsonAsync(PathOf(user), request, Contract.CleanUpRequest, _token);
            Assert.Equal((request, status), (request, refused.StatusCode));
        }
    }

    private static MimeMessage News(string subject, string from)
    {
        var letter = MailServer.Letter(subject, from: from);
        letter.Headers.Add("List-Unsubscribe", "<https://lists.example/leave>");
        return letter;
    }

    private static MimeMessage At(string subject, DateTimeOffset date, string from = "ben@example.org")
    {
        var letter = MailServer.Letter(subject, from: from);
        letter.Date = date;
        return letter;
    }

    private static string PathOf(TestUser user) => $"api/v1/accounts/{user.Account.AccountId.Value}/clean-ups";

    private async Task<Guid> FindFolderAsync(HttpClient browser, string role) => (await GetAsync(browser, "folders", Contract.FolderListResponse)).Items.Single(folder => folder.Role == role && !folder.IsShared).Id;

    private async Task<IReadOnlyList<CleanUp>> AddAsync(HttpClient browser, TestUser user, CleanUpRequest request)
    {
        using var answer = await browser.PostAsJsonAsync(PathOf(user), request, Contract.CleanUpRequest, _token);
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync(_token));
        return (await answer.Content.ReadFromJsonAsync(Contract.CleanUpList, _token))!.Items;
    }

    private async Task<CleanUp> WaitAsync(HttpClient browser, TestUser user, Guid id)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if ((await GetAsync(browser, $"accounts/{user.Account.AccountId.Value}/clean-ups", Contract.CleanUpList)).Items.Single(item => item.Id == id) is { LastRunAt: not null } done)
            {
                return done;
            }

            await Task.Delay(100, _token);
        }

        throw new TimeoutException("Nothing was cleared away.");
    }

    private async Task<IReadOnlyList<string>> SubjectsAsync(TestUser user, string name)
    {
        using var client = await server.Mail.OpenAsync(user.Address);
        var folder = await client.GetFolderAsync(name, _token);
        await folder.OpenAsync(FolderAccess.ReadOnly, _token);
        return [.. (await folder.FetchAsync(0, -1, MessageSummaryItems.Envelope, _token)).Select(message => message.Envelope!.Subject!).Order(StringComparer.Ordinal)];
    }
}
