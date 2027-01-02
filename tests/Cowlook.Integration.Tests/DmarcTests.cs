using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Services.Dmarc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Reports about mail in the name of a domain, from the message that brings them to what is said about them (architecture/08, section 12a).</summary>
public sealed class DmarcTests(CowlookServer server)
{
    private const string Address = "dmarc@example.org";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reports_that_arrive_become_numbers_and_advice()
    {
        await using var host = Start("v=DMARC1; p=none");
        var day = DateTimeOffset.UtcNow.Date.AddDays(-1);
        (string, int, bool, string)[] both = [("192.0.2.10", 40, true, "example.org"), ("198.51.100.20", 6, false, "news.example")];
        var user = await TestUser.SignInAsync(host,
            Report("Receiver One", "1", day, both), Report("Receiver One", "1", day, both),
            Report("Receiver Two", "1", day.AddDays(-1), [("192.0.2.10", 5, true, "example.org")], "zip"), Report("Receiver Three", "1", day, [("192.0.2.10", 1, true, "example.org")], "xml", domain: "second.example"),
            Forged(Report("Receiver One", "2", day, [("203.0.113.66", 9999, false, "example.org")])), MailServer.Letter("A question about DMARC", to: Address), Report("Receiver Four", "1", day, [("192.0.2.10", 7, true, "example.org")], to: "somebody@example.org"));
        using var browser = user.OpenBrowser(host);
        var path = $"api/v1/accounts/{user.Account.AccountId.Value}/dmarc";

        // Before anybody has asked, nothing is read.
        var empty = (await browser.GetFromJsonAsync(path, Contract.DmarcOverview, _token))!;
        Assert.Equal((null, 0, 0L), (empty.Setup, empty.Warnings.Count, empty.Totals.Messages));

        await SetUpAsync(browser, path, new(" DMARC@example.org "));
        var overview = await WaitAsync(browser, path);
        Assert.Equal((Address, "keep", 4), (overview.Setup!.Address, overview.Setup.AfterReading, overview.Setup.Reports));
        Assert.Equal(["example.org", "second.example"], overview.Domains);
        Assert.Equal(new DmarcTotals(51, 45, 6, 0, 0), overview.Totals);
        Assert.Equal([(40L, 6L), (0L, 0L)], overview.Timeline.TakeLast(2).Select(span => (span.Passed, span.Failed)));
        Assert.Equal([("192.0.2.10", "passes", 45L), ("198.51.100.20", "unaligned", 6L)], overview.Sources.Select(source => (source.Address, source.Kind, source.Messages)));
        Assert.Equal([("Receiver One", true), ("Receiver One", false), ("Receiver Two", true)], overview.Reports.Select(report => (report.Reporter, report.IsVerified)).OrderBy(report => report.Reporter).ThenByDescending(report => report.IsVerified));
        Assert.Equal(["addressMissing", "unaligned", "forgedReports", "unreadable"], overview.Warnings.Select(warning => warning.Code));
        Assert.Equal(("addressMissing", "v=DMARC1; p=none; rua=mailto:dmarc@example.org"), (overview.Record.State, overview.Record.Wanted));
        Assert.Equal(1, (await browser.GetFromJsonAsync($"{path}?domain=second.example&days=7", Contract.DmarcOverview, _token))!.Totals.Messages);

        // What comes later is read as well, and nothing twice.
        await user.DeliverAsync(host, "INBOX", Report("Receiver Two", "2", day, [("192.0.2.10", 2, true, "example.org")]));
        await host.Services.InScopeAsync(user.Scope, async services =>
        {
            // As if one that was seen after it had been stored before it.
            await services.GetRequiredService<IDmarcRepository>().NoteMessageAsync(user.Account, MessageId.New(), unreadable: 0, _token);
            return true;
        });
        await host.Services.GetRequiredService<DmarcWorker>().RunAsync(_token);
        await host.Services.GetRequiredService<DmarcWorker>().RunAsync(_token);
        overview = (await browser.GetFromJsonAsync(path, Contract.DmarcOverview, _token))!;
        Assert.Equal((53L, 5, 1L), (overview.Totals.Messages, overview.Setup!.Reports, overview.Warnings.Single(warning => warning.Code == "unreadable").Count));
        Assert.Equal(8, await server.Mail.CountAsync(user.Address, "INBOX"));

        // Somebody else gets none of it, and the end is the end.
        using var stranger = (await TestUser.SignInAsync(host)).OpenBrowser(host);
        using (var refused = await stranger.GetAsync(path, _token))
        {
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        using (var ended = await browser.DeleteAsync(path, _token))
        {
            Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        }

        Assert.Equal((null, 0L), (await browser.GetFromJsonAsync(path, Contract.DmarcOverview, _token))! is var after ? (after.Setup, after.Totals.Messages) : default);
        Assert.Equal(0, await host.Services.InScopeAsync(user.Scope, services => services.GetRequiredService<IDmarcRepository>().CountReportsAsync(user.Account, _token)));
    }

    [Fact]
    public async Task What_was_read_can_be_cleared_away_and_everything_else_stays()
    {
        await using var host = Start("v=DMARC1; p=reject; rua=mailto:dmarc@example.org");
        var day = DateTimeOffset.UtcNow.Date.AddDays(-1);
        var user = await TestUser.SignInAsync(host, Report("One", "1", day, [("192.0.2.10", 4, true, "example.org")]), MailServer.Letter("A question", to: Address), Forged(Report("Two", "1", day, [("192.0.2.10", 4, true, "example.org")])));
        using var browser = user.OpenBrowser(host);
        var path = $"api/v1/accounts/{user.Account.AccountId.Value}/dmarc";
        await SetUpAsync(browser, path, new(Address, "trash"));
        var overview = await WaitAsync(browser, path);
        Assert.Equal((2, "ok", 4L), (overview.Setup!.Reports, overview.Record.State, overview.Totals.Messages));
        Assert.Equal((2, 1), (await server.Mail.CountAsync(user.Address, "INBOX"), await server.Mail.CountAsync(user.Address, "Trash")));

        // With another address the search begins anew, and the reports of before stay.
        await user.DeliverAsync(host, "INBOX", Report("Three", "1", day, [("192.0.2.10", 1, true, "example.org")], to: "reports@example.org"));
        await SetUpAsync(browser, path, new("reports@example.org", "markRead"));
        overview = await WaitAsync(browser, path);
        Assert.Equal((3, 5L), (overview.Setup!.Reports, overview.Totals.Messages));

        using var refused = await browser.PutAsJsonAsync(path, new("no address"), Contract.DmarcSetupRequest, _token);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    private static MimeMessage Report(string reporter, string id, DateTime day, (string Address, int Count, bool IsAligned, string Domain)[] rows, string form = "gz", string domain = "example.org", string to = Address)
    {
        var (begin, end) = (new DateTimeOffset(day, TimeSpan.Zero).ToUnixTimeSeconds(), new DateTimeOffset(day, TimeSpan.Zero).AddDays(1).ToUnixTimeSeconds() - 1);
        var xml = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"<?xml version=\"1.0\"?><feedback><report_metadata><org_name>{reporter}</org_name><report_id>{id}</report_id><date_range><begin>{begin}</begin><end>{end}</end></date_range></report_metadata><policy_published><domain>{domain}</domain><p>none</p></policy_published>"));
        foreach (var row in rows)
        {
            var result = row.IsAligned ? "pass" : "fail";
            xml.Append(CultureInfo.InvariantCulture, $"<record><row><source_ip>{row.Address}</source_ip><count>{row.Count}</count><policy_evaluated><disposition>none</disposition><dkim>{result}</dkim><spf>{result}</spf></policy_evaluated></row><identifiers><header_from>{domain}</header_from></identifiers><auth_results><dkim><domain>{row.Domain}</domain><result>pass</result></dkim><spf><domain>{row.Domain}</domain><result>pass</result></spf></auth_results></record>");
        }

        var content = Encoding.UTF8.GetBytes(xml.Append("</feedback>").ToString());
        var name = $"receiver.example!{domain}!{begin}!{end}.xml";
        var packed = new MemoryStream();
        switch (form)
        {
            case "gz":
                using (var gzip = new GZipStream(packed, CompressionLevel.Optimal, leaveOpen: true))
                {
                    gzip.Write(content);
                }

                break;
            case "zip":
                using (var archive = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
                {
                    using var entry = archive.CreateEntry(name).Open();
                    entry.Write(content);
                }

                break;
            default:
                packed.Write(content);
                break;
        }

        var file = new MimePart(form == "xml" ? "text/xml" : $"application/{(form == "gz" ? "gzip" : "zip")}")
        {
            Content = new MimeContent(new MemoryStream(packed.ToArray())), ContentDisposition = new(ContentDisposition.Attachment) { FileName = form == "xml" ? name : $"{name}.{form}" }, ContentTransferEncoding = ContentEncoding.Base64
        };

        // Some send nothing but the archive.
        var letter = MailServer.Letter($"Report Domain: {domain} Submitter: receiver.example Report-ID: {id}", to: to);
        letter.Body = form == "zip" ? file : new Multipart("mixed") { new TextPart("plain") { Text = "This is a report." }, file };
        return letter;
    }

    private static MimeMessage Forged(MimeMessage letter)
    {
        letter.Headers.Insert(0, "Authentication-Results", "127.0.0.1; dkim=none; dmarc=fail (p=reject) header.from=example.org");
        letter.Headers.Insert(0, "Authentication-Results", "localhost; dkim=none; dmarc=fail (p=reject) header.from=example.org");
        return letter;
    }

    private async Task SetUpAsync(HttpClient browser, string path, DmarcSetupRequest request)
    {
        using var response = await browser.PutAsJsonAsync(path, request, Contract.DmarcSetupRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        Assert.Null((await response.Content.ReadFromJsonAsync(Contract.DmarcOverview, _token))!.Setup!.LastRunAt);
    }

    private async Task<DmarcOverview> WaitAsync(HttpClient browser, string path)
    {
        for (var attempt = 0; ; attempt++)
        {
            var overview = (await browser.GetFromJsonAsync(path, Contract.DmarcOverview, _token))!;
            if (overview.Setup?.LastRunAt is not null || attempt == 100)
            {
                Assert.NotNull(overview.Setup?.LastRunAt);
                return overview;
            }

            await Task.Delay(100, _token);
        }
    }

    private WebApplicationFactory<Program> Start(string text) => server.StartAnother(server.CreateDatabaseAsync().GetAwaiter().GetResult())
        .WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton<IDnsTexts>(new FakeDns(text))));

    private sealed class FakeDns(string text) : IDnsTexts
    {
        public Task<IReadOnlyList<string>?> FindAsync(string name, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<string>?>(name == "_dmarc.example.org" ? [text] : []);
    }
}
