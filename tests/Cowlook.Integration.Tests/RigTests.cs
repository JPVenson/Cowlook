using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Cowlook.Contracts;
using Cowlook.Core.Broker;
using Cowlook.Core.Credentials;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Repositories;
using Cowlook.Server.Http;
using Cowlook.Server.Services;
using Cowlook.Server.Setup;
using Cowlook.Tests;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>
/// The contract with the real mailcow, which changes every month. Skipped unless somebody asks for them, because they need
/// the test server of WP-004.
/// </summary>
public sealed class RigTests(CowlookServer server)
{
    private static readonly string[] People = ["plain", "tfa", "nosogo", "alias"];

    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Everybody_signs_in_at_mailcow_reads_mail_with_an_app_password_and_leaves_nothing_behind()
    {
        await using var rig = await RigInstallation.StartAsync(server);

        await Task.WhenAll(People.Select(name => SignInAndLeaveAsync(rig, name)));
    }

    [Fact]
    public async Task The_operator_learns_what_mailcow_refuses_and_clears_away_app_passwords()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var (code, output) = await rig.RunAsync("check-config --broker --probe");
        Assert.True(code == 0 && output.Contains("Result: all 2 work.", StringComparison.Ordinal), output);

        // The server must not see the secrets of the broker.
        (string, string)[] hidden = [("Cowlook:BackEnds:mailcow:OAuth2:ClientSecretFile", "/nowhere/secret"), ("Cowlook:BackEnds:mailcow:MailcowApi:KeyFile", "/nowhere/key")];
        (code, output) = await rig.RunAsync("check-config --probe", hidden);
        Assert.True(code == 0 && output.Contains("Result: all 10 work.", StringComparison.Ordinal) && output.Contains("smtp other", StringComparison.Ordinal), output);

        (code, output) = await rig.RunAsync("check-config --broker --probe", await rig.WriteOtherSecretAsync("Cowlook:BackEnds:mailcow:OAuth2:ClientSecretFile", "not-the-secret-of-this-client"));
        Assert.True(code == 69 && output.Contains("W PRB521", StringComparison.Ordinal) && !output.Contains("PRB520", StringComparison.Ordinal), output);
        (code, output) = await rig.RunAsync("check-config --broker --probe", await rig.WriteOtherSecretAsync("Cowlook:BackEnds:mailcow:MailcowApi:KeyFile", "not-a-key-of-mailcow"));
        Assert.True(code == 69 && output.Contains("W PRB520", StringComparison.Ordinal) && !output.Contains("PRB521", StringComparison.Ordinal), output);
        (code, output) = await rig.RunAsync("check-config --probe", [.. hidden, await rig.WriteOtherSecretAsync("Cowlook:Broker:TokenFile", "another-token-than-the-one-of-the-broker")]);
        Assert.True(code == 69 && output.Contains("W PRB519", StringComparison.Ordinal), output);

        // Without the authority of the test server its certificate is one of a stranger, and the finding says whose.
        (code, output) = await rig.RunAsync("check-config --probe", [.. hidden, ("Cowlook:BackEnds:mailcow:Tls:TrustAnchorFile", "/etc/ssl/certs/ca-certificates.crt")]);
        Assert.True(code == 69, output);
        Assert.Matches(@"W PRB512 imap +mail\.rig\.test:993: the certificate is not accepted for mail\.rig\.test; it is for .*mail\.rig\.test.*valid until \d{4}-", output);

        var others = await rig.ListAppPasswordsAsync("plain@rig.test");
        var (browser, _) = await SignInAsync(rig, "plain@rig.test");
        browser.Dispose();
        Assert.Single((await rig.ListAppPasswordsAsync("plain@rig.test")).Except(others));
        Assert.Equal((0, "0 app passwords removed, 1 mailboxes looked at.\n"), await rig.RunAsync("app-password sweep"));
        (code, output) = await rig.RunAsync("app-password sweep --all");
        Assert.True(code == 0, output);
        Assert.Matches(@"^1 app passwords removed, \d+ mailboxes looked at\.", output);
        Assert.Equal(others, await rig.ListAppPasswordsAsync("plain@rig.test"));
    }

    /// <summary>The verb <c>setup</c> with the network it finds here. scripts/install-test.sh tries it in its container.</summary>
    [Fact, UnsupportedOSPlatform("windows")]
    public async Task The_set_up_finds_mailcow_and_ends_when_every_connection_works()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var client = (await rig.CallAsync("get/oauth2-client/all"))!.AsArray()[^1]!;
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"setup-{Guid.NewGuid():N}")).FullName;
        try
        {
            var address = (await Dns.GetHostAddressesAsync(RigInstallation.Mailcow.Host, _token))[0];
            var place = await MailcowFinder.LocateAsync(RigInstallation.Mailcow.Host, address);
            Assert.Equal((true, true, $"{address}"), (place.IsHere, place.ServesPages, place.Address));
            Assert.False((await MailcowFinder.LocateAsync("mail.example.test", address)).IsHere);

            // First nobody trusts the authority of the test server, and the key is wrong.
            string[] answers = [RigInstallation.Mailcow.Host, "webmail.rig.test", "Rig", "yes", "own", "cowlook", "no", "yes", "yes", "yes", "yes", (string)client["client_id"]!, (string)client["client_secret"]!, "not-a-key", "", "k", "rig-rig-rig-rig-rig"];
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('\n', answers) + "\n"));
            using var output = new StringWriter();
            var files = new SetupFiles(root, installedAt: root);
            var checks = 0;
            var setup = new SetupCommand(files, new(input, output, isTyped: false, _ => null), new FakeSurroundings { Place = place }, () =>
            {
                if (++checks == 1)
                {
                    File.Copy(RigInstallation.TrustAnchor, Path.Combine(root, SetupFiles.Authority));
                }

                return SetupCheck.RunAsync(files, output);
            }, image: null);
            Assert.True(await setup.RunToEndAsync() == 0, $"{output}");
            Assert.Equal(3, checks);
            Assert.Matches("PRB512 imap[^~]*config/ca.pem is there[^~]*PRB520 mailcow API[^~]*Result: all 6 work", $"{output}");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>With the password of the mailbox and through the ports for mail programs, as at any provider.</summary>
    [Fact]
    public async Task A_mailbox_is_added_with_its_password_and_sends_over_a_connection_that_begins_readable()
    {
        var contract = CowlookJsonContext.Default;
        var subject = $"Added {Guid.NewGuid():N}";
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var request = new AccountLinkRequest(Guid.CreateVersion7(), "other", "alias@rig.test", "not-the-password");
        using (var refused = await browser.PostAsJsonAsync("api/v1/accounts", request, contract.AccountLinkRequest, _token))
        {
            await refused.AssertProblemAsync(422, ProblemCodes.CredentialsRefused);
        }

        await SendAsync("accounts", request with { Password = RigBrowser.Password }, contract.AccountLinkRequest, contract.AccountListResponse);
        try
        {
            var draft = await SendAsync("drafts", new("new", AccountId: request.Id), contract.DraftSeed, contract.Draft);
            Assert.Equal("alias@rig.test", draft.From.Address);
            using (var saved = await browser.PutAsJsonAsync($"api/v1/drafts/{draft.Id}", new(draft.From, [new(null, "plain@rig.test")], [], [], subject, "<p>Hello</p>"), contract.DraftContent, _token))
            {
                draft = (await saved.Content.ReadFromJsonAsync(contract.Draft, _token))!;
            }

            await SendAsync($"drafts/{draft.Id}/actions/send", new(draft.Etag, 0), contract.SendRequest, contract.OutboxItem);
            Assert.Equal("alias@rig.test", (await FindAsync("inbox", isAdded: false)).From?.Address);
            Assert.Equal(request.Id, (await FindAsync("sent", isAdded: true)).AccountId);
            using var rules = await browser.GetAsync($"api/v1/accounts/{request.Id}/rules", _token);
            Assert.Equal(HttpStatusCode.OK, rules.StatusCode);

            // Its calendars come from the same server with the same password, and invitations leave under its address.
            var calendar = await FindCalendarAsync();
            Assert.Equal((true, "server"), (calendar.CanInvite, calendar.Scheduling.OrganizerMail));
            var made = await SendAsync("events", new(Guid.CreateVersion7(), calendar.Id, new(new("zoned", "2027-01-04T12:00:00", "Europe/Berlin"), new("zoned", "2027-01-04T13:00:00", "Europe/Berlin"), subject), "Europe/Berlin"),
                contract.EventCreateRequest, contract.EventChangeResponse);
            Assert.Equal((request.Id, subject), (made.Event.Summary.AccountId, made.Event.Summary.Title));

            // The event and a contact go to the own mailbox and back. SOGo gets each of them as a new one of somebody else.
            var home = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.First(item => item.AccountId != request.Id && item.IsDefault);
            var books = (await browser.GetFromJsonAsync("api/v1/address-books", contract.AddressBookListResponse, _token))!.Items.Where(book => book is { CanWrite: true, Kind: "personal" }).ToList();
            var (ownBook, otherBook) = (books.First(book => book.AccountId != request.Id), books.First(book => book.AccountId == request.Id));
            var (eventId, contactId) = (made.Event.Summary.EventId, Guid.CreateVersion7());
            await SendAsync("contacts", new(contactId, otherBook.Id, new(DisplayName: subject, Notes: "Note")), contract.ContactCreateRequest, contract.ContactDetail);
            foreach (var (toCalendar, toBook) in new[] { (home, ownBook), (calendar, otherBook) })
            {
                eventId = await MoveAsync("events", eventId, "move-event", id => new(toCalendar.Id, id, "Europe/Berlin"), contract.ItemMoveRequest);
                contactId = await MoveAsync("contacts", contactId, "move-contact", id => new(toBook.Id, id), contract.ContactMoveRequest);
                var arrived = await browser.GetFromJsonAsync($"api/v1/events/{eventId}?zone=Europe/Berlin", contract.EventDetail, _token);
                Assert.Equal((toCalendar.Id, subject, true), (arrived!.Summary.CalendarId, arrived.Summary.Title, arrived.Summary.CanEdit));
                var person = await browser.GetFromJsonAsync($"api/v1/contacts/{contactId}", contract.ContactDetail, _token);
                Assert.Equal((toBook.Id, subject, "Note"), (person!.Summary.AddressBookId, person.Summary.DisplayName, person.Notes));
            }

            (await browser.DeleteAsync($"api/v1/events/{eventId}", _token)).EnsureSuccessStatusCode().Dispose();
            (await browser.DeleteAsync($"api/v1/contacts/{contactId}", _token)).EnsureSuccessStatusCode().Dispose();
        }
        finally
        {
            foreach (var (role, isAdded) in new[] { ("inbox", false), ("sent", true) })
            {
                var message = await FindAsync(role, isAdded);
                await SendAsync("messages/batch", new(new(MessageIds: [message.Id], SourceFolderId: message.FolderId), new("delete", IsPermanent: true)), contract.MessageBatchRequest, contract.MessageBatchResponse);
            }

            (await browser.DeleteAsync($"api/v1/accounts/{request.Id}", _token)).Dispose();
        }

        async Task<Guid> MoveAsync<TRequest>(string kind, Guid id, string action, Func<Guid, TRequest> create, JsonTypeInfo<TRequest> type)
        {
            var newId = Guid.CreateVersion7();
            using var response = await browser.PostAsJsonAsync($"api/v1/{kind}/{id}/actions/{action}", create(newId), type, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            using var gone = await browser.GetAsync($"api/v1/{kind}/{id}?zone=Europe/Berlin", _token);
            Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
            return newId;
        }

        async Task<CalendarSummary> FindCalendarAsync()
        {
            for (var attempt = 0; attempt < 75; attempt++)
            {
                if ((await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.FirstOrDefault(calendar => calendar.AccountId == request.Id && calendar.CanWrite) is { } calendar)
                {
                    return calendar;
                }

                await Task.Delay(400, _token);
            }

            throw new TimeoutException("The calendars of the added mailbox have not come.");
        }

        async Task<MessageSummary> FindAsync(string role, bool isAdded)
        {
            for (var attempt = 0; attempt < 150; attempt++)
            {
                var folder = (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.FirstOrDefault(folder => folder.Role == role && !folder.IsShared && folder.AccountId == request.Id == isAdded);
                if (folder is not null && (await SendAsync("messages/query", new(new([folder.Id]), new(Subject: subject)), contract.MessageQuery, contract.MessageWindow)).Items is [var row, ..])
                {
                    return row.Message;
                }

                await Task.Delay(400, _token);
            }

            throw new TimeoutException($"There is no message in {role}.");
        }

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var response = await browser.PostAsJsonAsync($"api/v1/{path}", body, requestType, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    [Fact]
    public async Task An_address_mailcow_makes_up_takes_mail_until_it_is_deleted()
    {
        var contract = CowlookJsonContext.Default;
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var own = (await browser.GetFromJsonAsync("api/v1/accounts", contract.AccountListResponse, _token))!.Items.Single();
        Assert.True(own.Capabilities.TemporaryAddresses);
        var route = $"api/v1/accounts/{own.Id}/temporary-addresses";
        var before = (await browser.GetFromJsonAsync(route, contract.TemporaryAddressList, _token))!.Items.Select(item => item.Address).ToHashSet();
        var purpose = $"Rig {Guid.NewGuid():N}";
        var made = (await ReadAsync(await browser.PostAsJsonAsync(route, new(7, purpose), contract.TemporaryAddressRequest, _token))).Items.Single(item => !before.Contains(item.Address));
        try
        {
            Assert.Equal((purpose, "@rig.test"), (made.Description, made.Address[made.Address.IndexOf('@', StringComparison.Ordinal)..]));
            Assert.InRange(made.EndsAt!.Value, DateTimeOffset.UtcNow.AddDays(6.9), DateTimeOffset.UtcNow.AddDays(7.1));
            Assert.InRange(made.CreatedAt, DateTimeOffset.UtcNow.AddHours(-26), DateTimeOffset.UtcNow.AddHours(26));
            Assert.Null((await ReadAsync(await browser.PutAsJsonAsync($"{route}/{Uri.EscapeDataString(made.Address)}", new(null), contract.TemporaryAddressRequest, _token))).Items.Single(item => item.Address == made.Address).EndsAt);
            Assert.InRange((await ReadAsync(await browser.PutAsJsonAsync($"{route}/{Uri.EscapeDataString(made.Address)}", new(1), contract.TemporaryAddressRequest, _token))).Items.Single(item => item.Address == made.Address).EndsAt!.Value,
                DateTimeOffset.UtcNow.AddHours(23), DateTimeOffset.UtcNow.AddHours(25));

            // Somebody else cannot touch it, and does not even see it.
            var (other, otherPrincipal) = await SignInAsync(rig, "alias@rig.test");
            using var __ = other;
            other.DefaultRequestHeaders.Add(ApiHeaders.Principal, otherPrincipal.Value.ToString("D"));
            var theirs = $"api/v1/accounts/{(await other.GetFromJsonAsync("api/v1/accounts", contract.AccountListResponse, _token))!.Items.Single().Id}/temporary-addresses";
            Assert.DoesNotContain((await other.GetFromJsonAsync(theirs, contract.TemporaryAddressList, _token))!.Items, item => item.Address == made.Address);
            using var refused = await other.PutAsJsonAsync($"{theirs}/{Uri.EscapeDataString(made.Address)}", new(1), contract.TemporaryAddressRequest, _token);
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
            (await other.DeleteAsync($"{theirs}/{Uri.EscapeDataString(made.Address)}", _token)).Dispose();
            Assert.Contains((await browser.GetFromJsonAsync(route, contract.TemporaryAddressList, _token))!.Items, item => item.Address == made.Address);
        }
        finally
        {
            Assert.DoesNotContain((await ReadAsync(await browser.DeleteAsync($"{route}/{Uri.EscapeDataString(made.Address)}", _token))).Items, item => item.Address == made.Address);
        }

        async Task<TemporaryAddressList> ReadAsync(HttpResponseMessage response)
        {
            using (response)
            {
                Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
                return (await response.Content.ReadFromJsonAsync(contract.TemporaryAddressList, _token))!;
            }
        }
    }

    [Fact]
    public async Task The_spam_filter_of_a_mailbox_is_changed_and_put_back()
    {
        var contract = CowlookJsonContext.Default;
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var own = (await browser.GetFromJsonAsync("api/v1/accounts", contract.AccountListResponse, _token))!.Items.Single();
        Assert.True(own.Capabilities.SpamFilter);
        var route = $"api/v1/accounts/{own.Id}/protection";
        var before = (await browser.GetFromJsonAsync(route, contract.MailProtection, _token))!;
        Assert.Equal(JunkStrictness.Usual, before.Strictness);
        var domain = $"rig-{Guid.NewGuid():N}.example";
        try
        {
            var changed = await ChangeAsync(new(JunkStrictness.Strict, "weekly", "all", !before.EncryptedArrival, !before.EncryptedSending, new(domain, true)));
            Assert.Equal((JunkStrictness.Strict, before.RefuseScore, "weekly", "all", !before.EncryptedArrival, !before.EncryptedSending),
                (changed.Strictness, changed.RefuseScore, changed.HeldBackMail, changed.HeldBackKinds, changed.EncryptedArrival, changed.EncryptedSending));
            Assert.True(changed.JunkScore < before.JunkScore);
            Assert.Contains(new($"*@{domain}", IsTrusted: true), changed.Senders);
            changed = await ChangeAsync(new(JunkStrictness.Lenient, Sender: new($"*@{domain}", false)));
            Assert.True(changed.JunkScore > before.JunkScore);
            Assert.Equal([new($"*@{domain}", IsTrusted: false)], changed.Senders.Where(sender => sender.Pattern.Contains(domain, StringComparison.Ordinal)));
        }
        finally
        {
            var after = await ChangeAsync(new(JunkStrictness.Usual, before.HeldBackMail, before.HeldBackKinds, before.EncryptedArrival, before.EncryptedSending, new(domain, null)));
            Assert.Equal(before with { Senders = [] }, after with { Senders = [] });
            Assert.Equal(before.Senders, after.Senders);
        }

        async Task<MailProtection> ChangeAsync(MailProtectionPatch patch)
        {
            using var response = await browser.PatchAsJsonAsync(route, patch, contract.MailProtectionPatch, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(contract.MailProtection, _token))!;
        }
    }

    [Fact]
    public async Task What_the_spam_filter_has_held_back_is_read_delivered_and_deleted_by_whom_it_was_for()
    {
        var contract = CowlookJsonContext.Default;
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        string wanted = $"Wanted {Guid.NewGuid():N}", unwanted = $"Unwanted {Guid.NewGuid():N}";
        if (await rig.HoldBackAsync(("plain@rig.test", wanted), ("plain@rig.test", unwanted), ("alias@rig.test", $"Foreign {Guid.NewGuid():N}")) is not [var first, var second, var foreign])
        {
            throw new InvalidOperationException();
        }

        try
        {
            var own = (await browser.GetFromJsonAsync("api/v1/accounts", contract.AccountListResponse, _token))!.Items.Single();
            Assert.True(own.Capabilities.Quarantine);
            var route = $"api/v1/accounts/{own.Id}/quarantine";
            var items = (await browser.GetFromJsonAsync(route, contract.QuarantineList, _token))!.Items;
            var item = items.Single(item => item.Id == first);
            Assert.Equal((wanted, "sender@elsewhere.example", 17.5, "rejected", true), (item.Subject, item.Sender, item.Score, item.Reason, item.CanRelease));
            Assert.InRange(item.HeldAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
            Assert.Contains(items, item => item.Id == second);
            Assert.DoesNotContain(items, item => item.Id == foreign);
            var preview = (await browser.GetFromJsonAsync($"{route}/{first}/preview", contract.QuarantinePreview, _token))!;
            Assert.Equal(wanted, preview.Subject);
            Assert.Contains("back (https://elsewhere.example/)", preview.Html!.Replace("<a>", "", StringComparison.Ordinal).Replace("</a>", "", StringComparison.Ordinal), StringComparison.Ordinal);

            using var refused = await browser.PostAsync($"{route}/{foreign}/actions/release", null, _token);
            await refused.AssertProblemAsync(404, ProblemCodes.NotFound);
            using var released = await browser.PostAsync($"{route}/{first}/actions/release", null, _token);
            Assert.True(released.IsSuccessStatusCode, await released.Content.ReadAsStringAsync(_token));
            using var deleted = await browser.DeleteAsync($"{route}/{second}", _token);
            Assert.True(deleted.IsSuccessStatusCode, await deleted.Content.ReadAsStringAsync(_token));
            Assert.Equal([foreign], (await rig.CallAsync("get/quarantine/all"))!.AsArray().Select(item => (int)item!["id"]!).Where(id => id == first || id == second || id == foreign));

            var arrived = await FindInInboxAsync();
            using var gone = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(MessageIds: [arrived.Id], SourceFolderId: arrived.FolderId), new("delete", IsPermanent: true)), contract.MessageBatchRequest, _token);
            gone.EnsureSuccessStatusCode();
        }
        finally
        {
            await rig.CallAsync("delete/qitem", new[] { $"{first}", $"{second}", $"{foreign}" });
        }

        async Task<MessageSummary> FindInInboxAsync()
        {
            for (var attempt = 0; attempt < 150; attempt++)
            {
                if ((await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.FirstOrDefault(folder => folder.Role == "inbox") is { } inbox)
                {
                    using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([inbox.Id])), contract.MessageQuery, _token);
                    if ((await response.Content.ReadFromJsonAsync(contract.MessageWindow, _token))!.Items.FirstOrDefault(row => row.Message.Subject?.Contains(wanted, StringComparison.Ordinal) == true) is { } row)
                    {
                        return row.Message;
                    }
                }

                await Task.Delay(400, _token);
            }

            throw new TimeoutException("The released message has not arrived.");
        }
    }

    [Fact]
    public async Task The_password_alone_is_not_enough_where_a_second_factor_exists()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        using var browser = TestUser.OpenAnonymousBrowser(rig.Server);
        using var mailcow = new RigBrowser(RigInstallation.CreateHandler());
        var start = await browser.GetAsync("auth/oauth/mailcow/start", _token);
        Assert.Null(await mailcow.ConfirmAsync(start.Headers.Location!, "tfa@rig.test", hasSecondFactor: false));
    }

    [Fact]
    public async Task A_typed_sender_is_decided_by_mailcow_before_and_when_the_message_is_sent()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var (browser, principal) = await SignInAsync(rig, "domain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var account = (await browser.GetFromJsonAsync("api/v1/senders", CowlookJsonContext.Default.SenderOptions, _token))!.Identities[0].AccountId;

        // The administrator has given this mailbox the whole domain. SOGo shows none of these addresses.
        var typed = $"typed-{Guid.NewGuid():N}@rig.test";
        Assert.Equal("allowed", (await CheckAsync(typed)).Verdict);
        Assert.Equal(("denied", "server-refused"), (await CheckAsync("somebody@elsewhere.test") is var refused ? (refused.Verdict, refused.Reason) : default));

        var created = await SendAsync(HttpMethod.Post, "drafts", new("new"), CowlookJsonContext.Default.DraftSeed, CowlookJsonContext.Default.Draft);
        var draft = await SendAsync(HttpMethod.Put, $"drafts/{created.Id}", new(new("Typed Sender", typed), [new(null, "plain@rig.test")], [], [new(null, "domain@rig.test")], "Typed sender", "<p>Hello</p>"),
            CowlookJsonContext.Default.DraftContent, CowlookJsonContext.Default.Draft);
        var item = await SendAsync(HttpMethod.Post, $"drafts/{draft.Id}/actions/send", new(draft.Etag, 0), CowlookJsonContext.Default.SendRequest, CowlookJsonContext.Default.OutboxItem);
        for (var attempt = 0; attempt < 150 && item.State is not ("done" or "failed" or "unknown"); attempt++)
        {
            await Task.Delay(200, _token);
            item = (await browser.GetFromJsonAsync("api/v1/outbox", CowlookJsonContext.Default.OutboxList, _token))!.Items.Single(other => other.Id == item.Id);
        }

        Assert.Equal(("done", null, 0), (item.State, item.Problem, item.Warnings.Count));

        Task<SenderVerdict> CheckAsync(string address) =>
            SendAsync(HttpMethod.Post, "senders/actions/check", new(account, address), CowlookJsonContext.Default.SenderCheck, CowlookJsonContext.Default.SenderVerdict);

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    /// <summary>The same letters go through mailcow's filter and through cowlook's search of old mail. mailcow searches with a full-text index.</summary>
    [Fact]
    public async Task A_receipt_goes_from_one_person_to_the_other()
    {
        var subject = $"Receipt {Guid.NewGuid():N}";
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        using var asker = await OpenAsync("plain@rig.test");
        using var reader = await OpenAsync("alias@rig.test");
        try
        {
            var draft = await SendAsync(asker, HttpMethod.Post, "drafts", new("new"), contract.DraftSeed, contract.Draft);
            draft = await SendAsync(asker, HttpMethod.Put, $"drafts/{draft.Id}", new(draft.From, [new(null, "alias@rig.test")], [], [], subject, "<p>Hello</p>", RequestsReceipt: true), contract.DraftContent, contract.Draft);
            await SendAsync(asker, HttpMethod.Post, $"drafts/{draft.Id}/actions/send", new(draft.Etag, 0), contract.SendRequest, contract.OutboxItem);
            var received = await WaitForAsync(reader, subject);
            Assert.Equal((true, "plain@rig.test"), (received.Info.Receipt?.IsFromSender, received.Info.Receipt?.Asker.Address));
            using (var answered = await reader.PostAsJsonAsync($"api/v1/messages/{received.Message.Summary.Id}/actions/answer-receipt", new(Send: true, Language: "en"), contract.ReceiptAnswer, _token))
            {
                Assert.True(answered.IsSuccessStatusCode, await answered.Content.ReadAsStringAsync(_token));
            }

            Assert.Null((await WaitForAsync(reader, subject)).Info.Receipt);
            var receipt = await WaitForAsync(asker, $"Read: {subject}");
            Assert.Equal(("alias@rig.test", null), (receipt.Message.Summary.From?.Address, receipt.Info.Receipt));
            Assert.Contains("was opened", receipt.Text, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var browser in new[] { asker, reader })
            {
                foreach (var folder in await ListFoldersAsync(browser))
                {
                    var found = await SendAsync(browser, HttpMethod.Post, "messages/query", new(new([folder.Id]), new(Subject: subject)), contract.MessageQuery, contract.MessageWindow);
                    if (found.Items.Count > 0)
                    {
                        await SendAsync(browser, HttpMethod.Post, "messages/batch", new(new(MessageIds: [.. found.Items.Select(item => item.Message.Id)], SourceFolderId: folder.Id), new("delete", IsPermanent: true)), contract.MessageBatchRequest, contract.MessageBatchResponse);
                    }
                }
            }
        }

        async Task<HttpClient> OpenAsync(string mailbox)
        {
            var (browser, principal) = await SignInAsync(rig, mailbox);
            browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
            return browser;
        }

        async Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(HttpClient browser) =>
            [.. (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.Where(folder => folder.Role is "inbox" or "sent" or "trash" or "drafts" or "junk" && !folder.IsShared)];

        async Task<MessageBody> WaitForAsync(HttpClient browser, string wanted)
        {
            for (var attempt = 0; attempt < 150; attempt++)
            {
                // Right after the first sign-in the folders are not known yet either.
                if ((await ListFoldersAsync(browser)).FirstOrDefault(folder => folder.Role == "inbox") is { Id: var inbox }
                    && (await SendAsync(browser, HttpMethod.Post, "messages/query", new(new([inbox]), new(Subject: wanted)), contract.MessageQuery, contract.MessageWindow))
                        .Items.FirstOrDefault(item => item.Message.Subject == wanted) is { } row)
                {
                    return (await browser.GetFromJsonAsync($"api/v1/messages/{row.Message.Id}/body", contract.MessageBody, _token))!;
                }

                await Task.Delay(400, _token);
            }

            throw new TimeoutException($"\"{wanted}\" did not arrive.");
        }

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpClient browser, HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    [Fact]
    public async Task A_rule_finds_in_old_mail_what_mailcows_filter_finds_in_new_mail()
    {
        const string Mailbox = "alias@rig.test";
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var (browser, principal) = await SignInAsync(rig, Mailbox);
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        await WaitAsync(async () => (await ListFoldersAsync()).Any(folder => folder.Role == "inbox"));
        var inbox = (await ListFoldersAsync()).Single(folder => folder.Role == "inbox");
        var mark = $"{Guid.NewGuid():N}"[..8];
        (string Name, RuleCondition Condition, string[] Expected)[] conditions =
        [
            ("word", new(RuleConditionTypes.Body, Values: ["harbour"]), ["one", "two"]),
            ("part", new(RuleConditionTypes.Body, Values: ["arbou"]), ["one", "two"]),
            ("phrase", new(RuleConditionTypes.Body, Values: ["rane is rea"]), ["one"]),
            ("either", new(RuleConditionTypes.SubjectOrBody, Values: ["größe"]), ["two", "three"]),
            ("header", new(RuleConditionTypes.Header, Values: ["ultipar"], Name: "Content-Type"), ["one", "two", "three"]),
            ("file", new(RuleConditionTypes.HasAttachment), ["three"])
        ];
        var before = (await browser.GetFromJsonAsync($"api/v1/accounts/{inbox.AccountId}/rules", contract.RuleSetDocument, _token))!;
        var targets = new Dictionary<string, FolderSummary>();
        try
        {
            foreach (var (name, _, _) in conditions)
            {
                targets.Add(name, await SendAsync(HttpMethod.Post, "folders", new(inbox.AccountId, null, $"{mark}-{name}"), contract.FolderCreateRequest, contract.FolderSummary));
            }

            // Every rule leaves the letter in the inbox and puts a copy into a folder of its own.
            var rules = await SaveRulesAsync([.. before.Items, .. conditions.Select(item => new RuleEntry($"{mark} {item.Name}", true, "all",
                [item.Condition, new(RuleConditionTypes.Subject, Values: [mark])], [], [new(RuleActionTypes.CopyToFolder, targets[item.Name].Id)], StopProcessing: false))]);
            await WriteAsync("one", "<p>The harbour <b>crane is ready</b>.</p>");
            await WriteAsync("two", "<p>Harbour: die Größe stimmt.</p>");
            await WriteAsync("three Größe", "<p>See the file.</p>", withFile: true);
            await WaitAsync(async () => (await ListAsync(inbox.Id)).Count == 3);

            foreach (var (name, _, expected) in conditions)
            {
                await WaitAsync(async () => (await ListAsync(targets[name].Id)).Count >= expected.Length);
                var filtered = (await ListAsync(targets[name].Id)).Select(ShortOf).Order().ToList();
                Assert.Equal((name, string.Join(' ', expected.Order())), (name, string.Join(' ', filtered)));
                var matches = await SendAsync(HttpMethod.Post, $"accounts/{inbox.AccountId}/rules/actions/match", new(rules.Items.Single(rule => rule.Name == $"{mark} {name}").Id!.Value, inbox.Id),
                    contract.RuleMatchRequest, contract.RuleMatches);
                var letters = await ListAsync(inbox.Id);
                Assert.Equal((name, string.Join(' ', filtered)), (name, string.Join(' ', letters.Where(letter => matches.MessageIds.Contains(letter.Id)).Select(ShortOf).Order())));
                Assert.Equal(filtered.Count, matches.Matched);
            }
        }
        finally
        {
            await SaveRulesAsync(before.Items);
            foreach (var folder in targets.Values)
            {
                // Into the trash first, and then for good.
                using var moved = await browser.DeleteAsync($"api/v1/folders/{folder.Id}?parentId={folder.ParentId}", _token);
            }

            foreach (var folder in (await ListFoldersAsync()).Where(folder => folder.Role is "inbox" or "sent" or "trash" or "drafts" || folder.Name.StartsWith(mark, StringComparison.Ordinal)))
            {
                if (await ListAsync(folder.Id) is { Count: > 0 } letters)
                {
                    using var deleted = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(MessageIds: [.. letters.Select(letter => letter.Id)], SourceFolderId: folder.Id), new("delete", IsPermanent: true)),
                        contract.MessageBatchRequest, _token);
                }

                if (folder.Name.StartsWith(mark, StringComparison.Ordinal))
                {
                    using var gone = await browser.DeleteAsync($"api/v1/folders/{folder.Id}?parentId={folder.ParentId}", _token);
                }
            }
        }

        string ShortOf(MessageSummary letter) => letter.Subject!.Split(' ')[1];

        async Task<IReadOnlyList<FolderSummary>> ListFoldersAsync() => (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items;

        async Task<IReadOnlyList<MessageSummary>> ListAsync(Guid folder) =>
            [.. (await SendAsync(HttpMethod.Post, "messages/query", new(new([folder]), new(Subject: mark)), contract.MessageQuery, contract.MessageWindow)).Items.Select(row => row.Message)];

        async Task WriteAsync(string subject, string html, bool withFile = false)
        {
            var draft = await ComposeCalls.CreateAsync(browser, new("new"));
            if (withFile)
            {
                await ComposeCalls.UploadAsync(browser, draft.Id, "plan.pdf", "application/pdf", new byte[2000]);
            }

            draft = await ComposeCalls.SaveAsync(browser, draft, new(new(null, Mailbox), [new(null, Mailbox)], [], [], $"{mark} {subject}", html));
            await ComposeCalls.WaitAsync(browser, (await ComposeCalls.SendAsync(browser, draft)).Id, SendStates.Done);
        }

        async Task<RuleSetDocument> SaveRulesAsync(IReadOnlyList<RuleEntry> items)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/accounts/{inbox.AccountId}/rules") { Content = JsonContent.Create(new(items), contract.RuleSetUpdate) };
            request.Headers.TryAddWithoutValidation("If-Match", "*");
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(contract.RuleSetDocument, _token))!;
        }

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }

        async Task WaitAsync(Func<Task<bool>> condition)
        {
            for (var attempt = 0; !await condition(); attempt++)
            {
                Assert.True(attempt < 120, "It has not happened in time.");
                await Task.Delay(500, _token);
            }
        }
    }

    [Fact]
    public async Task A_calendar_and_its_tasks_are_shared_with_a_colleague_who_adds_and_leaves_them()
    {
        const string Owner = "plain@rig.test", Colleague = "alias@rig.test";
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var (mine, theirs) = (await OpenAsync(Owner), await OpenAsync(Colleague));
        using var first = mine.Browser;
        using var second = theirs.Browser;
        var id = Guid.CreateVersion7();
        await SendAsync(first, HttpMethod.Post, "calendars", new(id, mine.Account, "Shared harbour"), contract.CalendarCreateRequest, contract.CalendarSummary);
        try
        {
            await SendAsync(first, HttpMethod.Post, "events", new(Guid.CreateVersion7(), id, Draft("Open"), "Europe/Berlin"), contract.EventCreateRequest, contract.EventChangeResponse);
            await SendAsync(first, HttpMethod.Post, "events", new(Guid.CreateVersion7(), id, Draft("Secret surprise") with { Classification = "private" }, "Europe/Berlin"), contract.EventCreateRequest, contract.EventChangeResponse);

            using var unknown = await first.PutAsJsonAsync($"api/v1/calendars/{id}/sharing", new("nobody-there@rig.test", "read", "busy", "busy"), contract.CalendarShareRequest, _token);
            Assert.Equal(["/person"], (await unknown.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
            var shares = await SendAsync(first, HttpMethod.Put, $"calendars/{id}/sharing", new(Colleague, "write", "busy", "none", CanCreate: true), contract.CalendarShareRequest, contract.CalendarShareList);
            Assert.Equal(["everybody", "person"], shares.Items.Select(share => share.Kind).Order());
            Assert.Equal(new(Colleague, "person", "Anna Alias", "write", "busy", "none", true, false), shares.Items.Single(share => share.Kind == "person"));

            var offered = (await second.GetFromJsonAsync($"api/v1/shared-calendars?accountId={theirs.Account}&owner={Uri.EscapeDataString(Owner)}", contract.SharedCalendarList, _token))!;
            Assert.Equal("Paula Plain", offered.Name);
            var shown = Assert.Single(offered.Items, calendar => calendar.Name == "Shared harbour");
            Assert.False(shown.IsAdded);
            var added = await SendAsync(second, HttpMethod.Post, "shared-calendars", new(theirs.Account, Owner, shown.Key), contract.SharedCalendarRequest, contract.CalendarSummary);
            Assert.Equal((Owner, "shared", true, true, false, false), (added.Owner, added.Kind, added.CanLeave, added.CanWrite, added.CanShare, added.RemindersEnabled));
            Assert.Equal(added.Id, (await SendAsync(second, HttpMethod.Post, "shared-calendars", new(theirs.Account, Owner, shown.Key), contract.SharedCalendarRequest, contract.CalendarSummary)).Id);

            // They see the title of one entry and of the other only when it is.
            var titles = Array.Empty<string>();
            for (var attempt = 0; attempt < 100 && titles.Length < 2; attempt++)
            {
                await Task.Delay(200, _token);
                titles = [.. (await SendAsync(second, HttpMethod.Post, "events/query", new(At("2027-01-01T00:00:00Z"), At("2027-02-01T00:00:00Z"), "Europe/Berlin", [added.Id]), contract.EventQuery, contract.EventWindow)).Items.Select(item => item.Title)];
            }

            Assert.Equal(2, titles.Length);
            Assert.Contains("Open", titles);
            Assert.DoesNotContain(titles, title => title.Contains("Secret", StringComparison.Ordinal));

            // Whoever plans a meeting sees when somebody is busy, and nothing else.
            var busy = (await SendAsync(second, HttpMethod.Post, "busy-times/query", new(theirs.Account, [Owner, "nobody-there@rig.test", "ann@example.org"], new(2027, 1, 5), new(2027, 1, 5), "Europe/Berlin"),
                contract.BusyQuery, contract.BusyTimes)).People;
            Assert.Equal([(Owner, true), ("nobody-there@rig.test", false), ("ann@example.org", false)], busy.Select(person => (person.Address, person.IsKnown)));
            Assert.Equal([new("2027-01-05T09:00:00", "2027-01-05T10:00:00"), new("2027-01-05T09:00:00", "2027-01-05T10:00:00")], busy[0].Periods);
            Assert.Empty(busy[1].Periods);

            // The same as a list of tasks, in which both of them write.
            var lists = (await second.GetFromJsonAsync("api/v1/task-lists?today=2026-12-28", contract.TaskListResponse, _token))!.Items;
            Assert.True(lists.Single(list => list.CalendarId == added.Id) is { CanLeave: true, CanWrite: true, Owner: Owner });
            await SendAsync(second, HttpMethod.Post, "tasks", new(Guid.CreateVersion7(), added.Id, new("From the colleague")), contract.TaskCreateRequest, contract.TaskDetail);
            using var refreshed = await first.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            var tasks = await SendAsync(first, HttpMethod.Post, "tasks/query", new(new(2026, 12, 28), "all", [id]), contract.TaskQuery, contract.TaskWindow);
            Assert.Equal("From the colleague", Assert.Single(tasks.Items).Title);

            // Leaving takes it out of the list, and the calendar is still there.
            using var left = await second.DeleteAsync($"api/v1/calendars/{added.Id}", _token);
            Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
            Assert.DoesNotContain((await second.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items, calendar => calendar.Id == added.Id);
            Assert.Contains((await first.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items, calendar => calendar.Id == id);
            using var removed = await first.DeleteAsync($"api/v1/calendars/{id}/sharing?person={Uri.EscapeDataString(Colleague)}", _token);
            Assert.Equal("everybody", Assert.Single((await removed.Content.ReadFromJsonAsync(contract.CalendarShareList, _token))!.Items).Kind);
        }
        finally
        {
            using var deleted = await first.DeleteAsync($"api/v1/calendars/{id}", _token);
        }

        static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, null);

        static EventDraft Draft(string title) => new(new("zoned", Local: "2027-01-05T09:00:00", Zone: "Europe/Berlin"), new("zoned", Local: "2027-01-05T10:00:00", Zone: "Europe/Berlin"), title);

        async Task<(HttpClient Browser, Guid Account)> OpenAsync(string mailbox)
        {
            var (browser, principal) = await SignInAsync(rig, mailbox);
            browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
            using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            var accounts = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Accounts;
            return (browser, Assert.Single(accounts, account => account.CanOpenShared).AccountId);
        }

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpClient browser, HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, $"{path}: {await response.Content.ReadAsStringAsync(_token)}");
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    [Fact]
    public async Task A_reminder_by_mail_arrives()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
        var calendar = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.First(item => item is { CanRemindByMail: true, IsDefault: true });
        var (id, title) = (Guid.CreateVersion7(), $"Ferry {Guid.NewGuid():N}");

        // SOGo looks every minute.
        var start = new DateTimeOffset(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute * TimeSpan.TicksPerMinute, TimeSpan.Zero).AddMinutes(3);
        using var made = await browser.PostAsJsonAsync("api/v1/events", new(id, calendar.Id, new(new("utc", Utc: start), new("utc", Utc: start.AddHours(1)), title, "Pier 4",
            Reminders: [new(MinutesBefore: 1, Action: "email")]), "UTC"), contract.EventCreateRequest, _token);
        Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(_token));
        Assert.Equal(("email", 1), (await made.Content.ReadFromJsonAsync(contract.EventChangeResponse, _token))!.Event.Reminders.Single() is var reminder ? (reminder.Action, reminder.MinutesBefore) : default);
        try
        {
            var inbox = (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.First(folder => folder.Role == "inbox").Id;
            MessageWindow? found = null;
            for (var attempt = 0; attempt < 120 && found is not { Total: > 0 }; attempt++)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), _token);
                using var answer = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([inbox]), new(Subject: title)), contract.MessageQuery, _token);
                found = await answer.Content.ReadFromJsonAsync(contract.MessageWindow, _token);
            }

            Assert.Equal(1, found!.Total);
            using var deleted = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new([found.Items[0].Message.Id], SourceFolderId: inbox), new("delete", IsPermanent: true)), contract.MessageBatchRequest, _token);
        }
        finally
        {
            using var gone = await browser.DeleteAsync($"api/v1/events/{id}", CancellationToken.None);
        }
    }

    /// <summary>mailcow looks for work once a minute, so this takes a few of them.</summary>
    [Fact]
    public async Task Mail_of_another_mailbox_is_fetched_once_the_password_is_right()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var name = $"Old {Guid.NewGuid().ToString("N")[..8]}";

        // The Dovecot of the other tests is the old provider. mailcow does not fetch from itself.
        var address = await RigInstallation.FindGatewayAsync();
        using var provider = new Passage(address, server.Mail.Imap);
        var old = $"{Guid.NewGuid():N}@old.example";
        await server.Mail.DeliverAsync(old, "INBOX", new MimeMessage([new MailboxAddress("Ann", "ann@example.org")], [new MailboxAddress("Me", old)], name, new TextPart("plain") { Text = "From long ago" }) { Date = DateTimeOffset.UtcNow.AddDays(-1) });
        await rig.CallAsync("add/syncjob_source", new { name, description = "", host1 = $"{address}", port1 = provider.Port, enc1 = "PLAIN", verify_cert = 0, auth_type = "PLAIN", scope = "user", users = (string[])["plain@rig.test"], active = 1 });
        var source = (int)((JsonArray)(await rig.CallAsync("get/syncjob_source/all"))!).Single(entry => (string)entry!["name"]! == name)!["id"]!;
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var account = (await browser.GetFromJsonAsync("api/v1/accounts", contract.AccountListResponse, _token))!.Items.Single().Id;
        var route = $"api/v1/accounts/{account}/mail-fetches";
        int? id = null;
        try
        {
            Assert.Contains(name, (await browser.GetFromJsonAsync(route, contract.MailFetchList, _token))!.Sources.Select(item => item.Name));
            using var made = await browser.PostAsJsonAsync(route, new(source, old, "wrong", 20, 30, name), contract.MailFetchRequest, _token);
            Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(_token));
            var fetch = (await made.Content.ReadFromJsonAsync(contract.MailFetchList, _token))!.Items.Single(item => item.SourceName == name);
            id = fetch.Id;
            Assert.Equal((old, "waiting", 20, 30, name, true), (fetch.UserName, fetch.State, fetch.IntervalMinutes, fetch.MaxAgeDays, fetch.Folder, fetch.IsActive));
            var refused = await WaitAsync();
            Assert.True(refused == "credentials", $"{refused}: {await rig.CallAsync("get/syncjobs/plain@rig.test")}");

            using var corrected = await browser.PatchAsJsonAsync($"{route}/{id}", new(Password: MailServer.Password), contract.MailFetchPatch, _token);
            Assert.True(corrected.IsSuccessStatusCode, await corrected.Content.ReadAsStringAsync(_token));
            var finished = await WaitAsync();
            Assert.True(finished == "done", $"{finished}: {await rig.CallAsync("get/syncjobs/plain@rig.test")}");
            Assert.True(await HasArrivedAsync());
            using var paused = await browser.PatchAsJsonAsync($"{route}/{id}", new(IsActive: false), contract.MailFetchPatch, _token);
            Assert.False((await paused.Content.ReadFromJsonAsync(contract.MailFetchList, _token))!.Items.Single(item => item.Id == id).IsActive);
        }
        finally
        {
            if (id is not null)
            {
                using var gone = await browser.DeleteAsync($"{route}/{id}", CancellationToken.None);
                Assert.DoesNotContain((await gone.Content.ReadFromJsonAsync(contract.MailFetchList, CancellationToken.None))!.Items, item => item.Id == id);
            }

            await rig.CallAsync("delete/syncjob_source", new[] { $"{source}" });
        }

        async Task<bool> HasArrivedAsync()
        {
            for (var tries = 0; tries < 30; tries++)
            {
                using var synchronised = await browser.PostAsync($"api/v1/accounts/{account}/actions/sync", null, _token);
                if ((await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.FirstOrDefault(folder => folder.Name == name) is { } folder)
                {
                    var folders = (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.Where(item => item.Id == folder.Id || item.ParentId == folder.Id).Select(item => item.Id).ToArray();
                    using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new(folders), new(Subject: name)), contract.MessageQuery, _token);
                    if (response.IsSuccessStatusCode && (await response.Content.ReadFromJsonAsync(contract.MessageWindow, _token))!.Items.Count > 0)
                    {
                        using var removed = await browser.DeleteAsync($"api/v1/folders/{folder.Id}?permanent=true", _token);
                        return true;
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(1), _token);
            }

            return false;
        }

        async Task<string> WaitAsync()
        {
            for (var tries = 0; tries < 60; tries++)
            {
                var state = (await browser.GetFromJsonAsync(route, contract.MailFetchList, _token))!.Items.Single(item => item.Id == id).State;
                if (state is not ("waiting" or "running"))
                {
                    return state;
                }

                await Task.Delay(TimeSpan.FromSeconds(3), _token);
            }

            return "never";
        }
    }

    [Fact]
    public async Task A_room_is_booked_once_and_free_again_afterwards()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var name = $"Harbour {Guid.NewGuid().ToString("N")[..8]}";
        await rig.CallAsync("add/resource", new { description = name, domain = "rig.test", kind = "location", multiple_bookings = 1, active = 1 });
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
        var calendar = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.First(item => item is { CanInvite: true, IsDefault: true });
        var room = (await browser.GetFromJsonAsync($"api/v1/accounts/{calendar.AccountId}/rooms", contract.RoomList, _token))!.Items.Single(item => item.Name == name);
        Guid first = Guid.CreateVersion7(), second = Guid.CreateVersion7();
        try
        {
            using var made = await BookAsync(first, 10);
            Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(_token));
            using var again = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            var stored = (await browser.GetFromJsonAsync($"api/v1/events/{first}?zone=UTC", contract.EventDetail, _token))!;
            Assert.Equal(("room", "accepted"), stored.Attendees.Where(attendee => attendee.Address.Equals(room.Address, StringComparison.OrdinalIgnoreCase)).Select(attendee => (attendee.Kind, attendee.Response)).Single());
            Assert.Equal("2027-02-03T10:00:00", Assert.Single(await ListBusyAsync()).Start[..19]);

            using (var refused = await BookAsync(second, 10))
            {
                var problem = await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
                Assert.Contains(name, problem.Detail, StringComparison.Ordinal);
                Assert.DoesNotContain("reject", problem.Detail, StringComparison.Ordinal);
            }

            using var later = await BookAsync(second, 12);
            Assert.True(later.IsSuccessStatusCode, await later.Content.ReadAsStringAsync(_token));
            Assert.Equal(2, (await ListBusyAsync()).Count);
            foreach (var id in new[] { first, second })
            {
                using var gone = await browser.DeleteAsync($"api/v1/events/{id}", _token);
                Assert.True(gone.IsSuccessStatusCode, await gone.Content.ReadAsStringAsync(_token));
            }

            Assert.Empty(await ListBusyAsync());
        }
        finally
        {
            foreach (var id in new[] { first, second })
            {
                (await browser.DeleteAsync($"api/v1/events/{id}", CancellationToken.None)).Dispose();
            }

            await rig.CallAsync("delete/resource", new[] { room.Address });
        }

        Task<HttpResponseMessage> BookAsync(Guid id, int hour) => browser.PostAsJsonAsync("api/v1/events", new(id, calendar.Id, new(new("zoned", $"2027-02-03T{hour}:00:00", "UTC"), new("zoned", $"2027-02-03T{hour + 1}:00:00", "UTC"), "Room try",
            Attendees: [new(room.Address, room.Name, Kind: room.Kind)]), "UTC"), contract.EventCreateRequest, _token);

        async Task<IReadOnlyList<BusyPeriod>> ListBusyAsync()
        {
            using var answer = await browser.PostAsJsonAsync("api/v1/busy-times/query", new(calendar.AccountId, [room.Address], new(2027, 2, 3), new(2027, 2, 3), "UTC"), contract.BusyQuery, _token);
            Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync(_token));
            return (await answer.Content.ReadFromJsonAsync(contract.BusyTimes, _token))!.People.Single().Periods;
        }
    }

    [Fact]
    public async Task A_calendar_is_left_out_of_what_others_see_as_busy()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
        var calendar = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.First(item => item is { CanInvite: true, IsDefault: true });
        Assert.True(calendar.MakesBusy);
        var id = Guid.CreateVersion7();
        using var made = await browser.PostAsJsonAsync("api/v1/events", new(id, calendar.Id, new(new("zoned", "2027-02-04T10:00:00", "UTC"), new("zoned", "2027-02-04T11:00:00", "UTC"), "Busy try"), "UTC"), contract.EventCreateRequest, _token);
        Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(_token));
        try
        {
            Assert.Equal(1, await CountBusyAsync());
            Assert.False(await SetAsync(false));
            Assert.Equal(0, await CountBusyAsync());
        }
        finally
        {
            Assert.True(await SetAsync(true));
            (await browser.DeleteAsync($"api/v1/events/{id}", CancellationToken.None)).Dispose();
        }

        async Task<bool?> SetAsync(bool makesBusy)
        {
            using var response = await browser.PatchAsJsonAsync($"api/v1/calendars/{calendar.Id}", new(MakesBusy: makesBusy), contract.CalendarChangeRequest, CancellationToken.None);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(CancellationToken.None));
            return (await response.Content.ReadFromJsonAsync(contract.CalendarSummary, CancellationToken.None))!.MakesBusy;
        }

        async Task<int> CountBusyAsync()
        {
            using var answer = await browser.PostAsJsonAsync("api/v1/busy-times/query", new(calendar.AccountId, ["plain@rig.test"], new(2027, 2, 4), new(2027, 2, 4), "UTC"), contract.BusyQuery, _token);
            Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync(_token));
            return (await answer.Content.ReadFromJsonAsync(contract.BusyTimes, _token))!.People.Single().Periods.Count;
        }
    }

    [Fact]
    public async Task What_belongs_to_an_event_survives_at_the_server()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
        var calendar = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items.First(item => item is { CanLink: true, IsDefault: true });
        var id = Guid.CreateVersion7();
        using var made = await browser.PostAsJsonAsync("api/v1/events", new(id, calendar.Id, new(new("zoned", "2027-02-01T10:00:00", "Europe/Berlin"), new("zoned", "2027-02-01T11:00:00", "Europe/Berlin"), "Extras",
            Categories: ["Travel", "Über, alles"], JoinUrl: "https://meet.example.org/abc", Links: [new("https://example.org/plan?a=1&b=2", "The; plan"), new("https://example.org/map")]), "UTC"), contract.EventCreateRequest, _token);
        Assert.True(made.IsSuccessStatusCode, await made.Content.ReadAsStringAsync(_token));
        try
        {
            using var again = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            var stored = (await browser.GetFromJsonAsync($"api/v1/events/{id}?zone=UTC", contract.EventDetail, _token))!;
            Assert.Equal(["Travel", "Über, alles"], stored.Summary.Categories);
            Assert.Equal("https://meet.example.org/abc", stored.Summary.JoinUrl);
            Assert.Equal([("https://example.org/plan?a=1&b=2", "The plan"), ("https://example.org/map", null)], stored.Attachments.Select(file => (file.Link, file.Name)));
        }
        finally
        {
            using var gone = await browser.DeleteAsync($"api/v1/events/{id}", CancellationToken.None);
        }
    }

    [Fact]
    public async Task An_address_book_is_shared_with_a_colleague_who_adds_changes_and_leaves_it()
    {
        const string Owner = "plain@rig.test", Colleague = "alias@rig.test";
        byte[] picture = [0xFF, 0xD8, 0xFF, .. Enumerable.Range(0, 30_000).Select(number => (byte)number)];
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        using var mine = await OpenAsync(Owner);
        using var theirs = await OpenAsync(Colleague);
        var usual = (await ListBooksAsync(mine)).Single(book => book.IsDefault);
        Assert.Equal((true, false, true, false), (usual.CanRename, usual.CanDelete, usual.CanShare, usual.CanLeave));
        var account = (await ListBooksAsync(theirs)).Single(book => book.IsDefault).AccountId;
        var id = Guid.CreateVersion7();
        var made = await SendAsync(mine, HttpMethod.Post, "address-books", new(id, usual.AccountId, "Harbour people"), contract.AddressBookCreateRequest, contract.AddressBookSummary);
        Assert.Equal(("Harbour people", true), (made.Name, made.CanDelete));
        var copy = Guid.CreateVersion7();
        await SendAsync(mine, HttpMethod.Post, "address-books", new(copy, usual.AccountId, "Harbour copy"), contract.AddressBookCreateRequest, contract.AddressBookSummary);
        try
        {
            await SendAsync(mine, HttpMethod.Post, "contacts", new(Guid.CreateVersion7(), id, new(Company: "Ropes Ltd", Emails: [new("ropes@example.org")], Photo: picture)), contract.ContactCreateRequest, contract.ContactDetail);
            Assert.Equal("Harbour crew", (await SendAsync(mine, HttpMethod.Patch, $"address-books/{id}", new("Harbour crew"), contract.AddressBookChangeRequest, contract.AddressBookSummary)).Name);
            using (var unknown = await mine.PutAsJsonAsync($"api/v1/address-books/{id}/access", new("nobody-there@rig.test"), contract.AddressBookShareRequest, _token))
            {
                Assert.Equal(["/person"], (await unknown.AssertProblemAsync(400, ProblemCodes.ValidationFailed)).Pointers());
            }

            // New contacts can go to another address book than the first one of SOGo, and a web address stays as it is.
            Assert.True((await SendAsync(mine, HttpMethod.Patch, $"address-books/{copy}", new(IsDefault: true), contract.AddressBookChangeRequest, contract.AddressBookSummary)).IsDefault);
            var sails = await SendAsync(mine, HttpMethod.Post, "contacts", new(Guid.CreateVersion7(), null, new(Company: "Sails Ltd", WebAddresses: [new("www.example.org/a,b;c", "work")])), contract.ContactCreateRequest, contract.ContactDetail);
            Assert.Equal((copy, new ContactWebAddress("https://www.example.org/a,b;c", "work")), (sails.Summary.AddressBookId, sails.WebAddresses!.Single()));
            Assert.Equal(copy, (await ListBooksAsync(mine)).Single(book => book.IsDefault).Id);
            await SendAsync(mine, HttpMethod.Patch, $"address-books/{usual.Id}", new(IsDefault: true), contract.AddressBookChangeRequest, contract.AddressBookSummary);

            // At first they may only read.
            var shares = await SendAsync(mine, HttpMethod.Put, $"address-books/{id}/access", new(Colleague), contract.AddressBookShareRequest, contract.AddressBookShareList);
            Assert.Equal([new("everybody", "everybody", null, false, false, false, false), new(Colleague, "person", "Anna Alias", true, false, false, false)], shares.Items);
            var offered = (await theirs.GetFromJsonAsync($"api/v1/shared-address-books?accountId={account}&owner={Uri.EscapeDataString(Owner)}", contract.SharedAddressBookList, _token))!;
            Assert.Equal("Paula Plain", offered.Name);
            var shown = Assert.Single(offered.Items, book => book.Name == "Harbour crew");
            Assert.Equal((false, false), (shown.CanWrite, shown.IsAdded));
            var added = await SendAsync(theirs, HttpMethod.Post, "shared-address-books", new(account, Owner, shown.Key), contract.SharedAddressBookRequest, contract.AddressBookSummary);
            Assert.Equal(("Harbour crew", "shared", Owner), (added.Name, added.Kind, added.Owner));
            Assert.Equal((true, false, false, false, false), (added.CanLeave, added.CanWrite, added.CanRename, added.CanDelete, added.CanShare));
            Assert.Equal(added.Id, (await SendAsync(theirs, HttpMethod.Post, "shared-address-books", new(account, Owner, shown.Key), contract.SharedAddressBookRequest, contract.AddressBookSummary)).Id);
            for (var attempt = 0; attempt < 100 && (await ListBooksAsync(theirs)).Single(book => book.Id == added.Id).ContactCount == 0; attempt++)
            {
                await Task.Delay(200, _token);
            }

            var people = await SendAsync(theirs, HttpMethod.Post, "contacts/query", new([added.Id]), contract.ContactQuery, contract.ContactWindow);
            var ropes = Assert.Single(people.Items);
            Assert.Equal(("Ropes Ltd", true), (ropes.DisplayName, ropes.HasPhoto));
            Assert.Equal(picture, await theirs.GetByteArrayAsync($"api/v1/contacts/{ropes.ContactId}/photo", _token));
            using (var refused = await theirs.PostAsJsonAsync("api/v1/contacts", new(Guid.CreateVersion7(), added.Id, new(Company: "Sails Ltd")), contract.ContactCreateRequest, _token))
            {
                await refused.AssertProblemAsync(403, ProblemCodes.PermissionDenied);
            }

            // Then they may write, and both see it.
            await SendAsync(mine, HttpMethod.Put, $"address-books/{id}/access", new(Colleague, true, true, true, true), contract.AddressBookShareRequest, contract.AddressBookShareList);
            using (var refreshed = await theirs.PostAsync("api/v1/calendars/actions/refresh", null, _token))
            {
                Assert.True((await ListBooksAsync(theirs)).Single(book => book.Id == added.Id).CanWrite);
            }

            await SendAsync(theirs, HttpMethod.Post, "contacts", new(Guid.CreateVersion7(), added.Id, new(Company: "Sails Ltd")), contract.ContactCreateRequest, contract.ContactDetail);
            using (var refreshed = await mine.PostAsync("api/v1/calendars/actions/refresh", null, _token))
            {
                var both = await SendAsync(mine, HttpMethod.Post, "contacts/query", new([id]), contract.ContactQuery, contract.ContactWindow);
                Assert.Equal(["Ropes Ltd", "Sails Ltd"], both.Items.Select(contact => contact.DisplayName));
            }

            // A distribution list in the form of SOGo, which drops everybody without a contact in the same book.
            var list = await SendAsync(mine, HttpMethod.Post, "contacts", new(Guid.CreateVersion7(), id, new(DisplayName: "Crew; all", Notes: "On deck",
                Members: [new("Größe, Ann", "ann@example.org"), new(null, "ben@example.org")])), contract.ContactCreateRequest, contract.ContactDetail);
            Assert.Equal(["Größe, Ann ann@example.org", "ben@example.org ben@example.org"], list.Members.Select(member => $"{member.Name} {member.Address}"));
            Assert.All(list.Members, member => Assert.NotNull(member.ContactId));
            list = await SendAsync(mine, HttpMethod.Patch, $"contacts/{list.Summary.ContactId}", new(DisplayName: "Crew", Members: [new(null, "ben@example.org"), new("Cleo", "cleo@example.org")]), contract.ContactChangeRequest, contract.ContactDetail);
            Assert.Equal(("Crew", "On deck", 2), (list.Summary.DisplayName, list.Notes, list.Members.Count));
            using (var refreshed = await theirs.PostAsync("api/v1/calendars/actions/refresh", null, _token))
            {
                var seen = Assert.Single((await SendAsync(theirs, HttpMethod.Post, "contacts/query", new([added.Id], Kind: "list"), contract.ContactQuery, contract.ContactWindow)).Items);
                Assert.Equal(["ben@example.org", "cleo@example.org"], (await theirs.GetFromJsonAsync($"api/v1/contacts/{seen.ContactId}", contract.ContactDetail, _token))!.Members.Select(member => member.Address!));
            }

            // The address book as a file has a form every program reads, also of the list, and what was taken out can come back.
            var file = await mine.GetByteArrayAsync($"api/v1/address-books/{id}/export", _token);
            Assert.DoesNotContain("VLIST", Encoding.UTF8.GetString(file), StringComparison.Ordinal);
            foreach (var expected in new ImportResponse[] { new(6, 6, 0, 0, null), new(6, 0, 6, 0, null) })
            {
                using var import = await mine.PostAsync($"api/v1/address-books/{copy}/actions/import-contacts", new ByteArrayContent(file), _token);
                Assert.Equal(expected, await import.Content.ReadFromJsonAsync(contract.ImportResponse, _token));
            }

            var again = Assert.Single((await SendAsync(mine, HttpMethod.Post, "contacts/query", new([copy], Kind: "list"), contract.ContactQuery, contract.ContactWindow)).Items);
            Assert.Equal(["ben@example.org", "cleo@example.org"], (await mine.GetFromJsonAsync($"api/v1/contacts/{again.ContactId}", contract.ContactDetail, _token))!.Members.Select(member => member.Address!).Order());

            // Leaving takes it out of the list, and the book is still there.
            Assert.Equal(HttpStatusCode.NoContent, (await theirs.DeleteAsync($"api/v1/address-books/{added.Id}", _token)).StatusCode);
            Assert.DoesNotContain(await ListBooksAsync(theirs), book => book.Kind == "shared");
            Assert.Equal(6, (await ListBooksAsync(mine)).Single(book => book.Id == id).ContactCount);
            using var removed = await mine.DeleteAsync($"api/v1/address-books/{id}/access?person={Uri.EscapeDataString(Colleague)}", _token);
            Assert.Equal("everybody", Assert.Single((await removed.Content.ReadFromJsonAsync(contract.AddressBookShareList, _token))!.Items).Kind);
        }
        finally
        {
            foreach (var book in new[] { id, copy })
            {
                Assert.Equal(HttpStatusCode.NoContent, (await mine.DeleteAsync($"api/v1/address-books/{book}", _token)).StatusCode);
            }
        }

        async Task<HttpClient> OpenAsync(string mailbox)
        {
            var (browser, principal) = await SignInAsync(rig, mailbox);
            browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
            using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            return browser;
        }

        async Task<IReadOnlyList<AddressBookSummary>> ListBooksAsync(HttpClient browser) => (await browser.GetFromJsonAsync("api/v1/address-books", contract.AddressBookListResponse, _token))!.Items;

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpClient browser, HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }
    }

    [Fact]
    public async Task A_meeting_is_made_moved_and_cancelled_in_SOGo_with_an_app_password()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var others = await rig.ListAppPasswordsAsync("plain@rig.test");
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var contract = CowlookJsonContext.Default;
        for (var attempt = 0; ; attempt++)
        {
            // mailcow checks the password with every request, which can take two seconds each on a busy machine. The answer then says
            // that the work goes on.
            using var refreshed = await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token);
            var answer = (await refreshed.Content.ReadFromJsonAsync(contract.CalendarRefreshResponse, _token))!;
            if (answer.IsComplete)
            {
                break;
            }

            Assert.True(attempt < 5 && answer.Accounts[0].State != "failed", $"{answer.Accounts[0]}");
        }

        var calendars = (await browser.GetFromJsonAsync("api/v1/calendars", contract.CalendarListResponse, _token))!.Items;
        var personal = Assert.Single(calendars, calendar => calendar.IsDefault);
        Assert.Equal((true, false, true, "server", "server"), (personal.CanInvite, personal.CanManage, personal.HoldsTasks, personal.Scheduling.OrganizerMail, personal.Scheduling.Replies));
        var other = await SendAsync("POST", "calendars", new CalendarCreateRequest(Guid.CreateVersion7(), personal.AccountId, "Rig test", "#107C10"), contract.CalendarCreateRequest, contract.CalendarSummary);
        try
        {
            var id = Guid.CreateVersion7();
            EventTime Time(string local) => new("zoned", $"2027-06-01T{local}", "Europe/Berlin");
            var created = (await SendAsync("POST", "events", new EventCreateRequest(id, personal.Id, new(Time("10:00:00"), Time("11:00:00"), "Rig meeting",
                Reminders: [new(MinutesBefore: 10)], Attendees: [new("alias@rig.test", "Alias")]), "Europe/Berlin"), contract.EventCreateRequest, contract.EventChangeResponse)).Event;
            Assert.Equal(("Rig meeting", true, true, "plain@rig.test"), (created.Summary.Title, created.Summary.IsOrganizer, created.Summary.CanEdit, created.Summary.Organizer!.Address));
            Assert.Contains("DTSTART;TZID=Europe/Berlin:20270601T100000", await ReadCopyAsync($"{id}"));

            var moved = (await SendAsync("PATCH", $"events/{id}", new EventChangeRequest(new(Time("14:00:00"), Time("15:00:00")), "Europe/Berlin"), contract.EventChangeRequest, contract.EventChangeResponse)).Event;
            Assert.Equal("2027-06-01T14:00:00", moved.Summary.DisplayStart);
            Assert.Contains("DTSTART;TZID=Europe/Berlin:20270601T140000", await ReadCopyAsync($"{id}"));

            // Into another calendar: the attendee does not notice.
            using (var response = await browser.PostAsJsonAsync($"api/v1/events/{id}/actions/move-event", new(other.Id), contract.ItemMoveRequest, _token))
            {
                Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            }

            Assert.Equal(other.Id, (await browser.GetFromJsonAsync($"api/v1/events/{id}?zone=UTC", contract.EventDetail, _token))!.Summary.CalendarId);
            Assert.Contains("DTSTART;TZID=Europe/Berlin:20270601T140000", await ReadCopyAsync($"{id}"));

            Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync($"api/v1/events/{id}", _token)).StatusCode);
            Assert.Null(await ReadCopyAsync($"{id}"));

            var task = await SendAsync("POST", "tasks", new TaskCreateRequest(Guid.CreateVersion7(), other.Id, new("Rig task", "Notes", [new("Step", true)], Due: new("date", Date: new DateOnly(2027, 6, 1)))),
                contract.TaskCreateRequest, contract.TaskDetail);
            Assert.Equal(("Notes", 1, new DateOnly(2027, 6, 1)), (task.Notes, task.Summary.CompletedStepCount, task.Summary.Due!.Date));
            var done = await SendAsync("POST", $"tasks/{task.Summary.TaskId}/actions/complete", new TaskCompleteRequest(), contract.TaskCompleteRequest, contract.TaskDetail);
            Assert.True(done.Summary.IsCompleted);

            // Events of a file. A meeting of the person among them is no reason to write to anybody.
            var uid = $"rig-{id}";
            var file = $"""
                BEGIN:VCALENDAR
                VERSION:2.0
                PRODID:-//Other//EN
                BEGIN:VEVENT
                UID:{uid}
                DTSTAMP:20261201T080000Z
                SUMMARY:Imported meeting
                DTSTART:20270602T080000Z
                DTEND:20270602T090000Z
                ORGANIZER:mailto:plain@rig.test
                ATTENDEE;PARTSTAT=NEEDS-ACTION:mailto:alias@rig.test
                END:VEVENT
                BEGIN:VEVENT
                UID:{uid}-local
                DTSTAMP:20261201T080000Z
                SUMMARY:Breakfast, with cake
                DTSTART:20270603T080000
                DTEND:20270603T090000
                END:VEVENT
                END:VCALENDAR

                """;
            Assert.Equal(new(2, 2, 0, 0, null), await ImportAsync(file));
            Assert.Equal(new(2, 0, 2, 0, null), await ImportAsync(file));
            var rows = (await SendAsync("POST", "events/query", new EventQuery(new(2027, 6, 2, 0, 0, 0, TimeSpan.Zero), new(2027, 6, 4, 0, 0, 0, TimeSpan.Zero), "Europe/Berlin", [other.Id]), contract.EventQuery, contract.EventWindow)).Items;
            Assert.Equal([("Imported meeting", "2027-06-02T10:00:00", false), ("Breakfast, with cake", "2027-06-03T08:00:00", false)], rows.Select(row => (row.Title, row.DisplayStart, row.HasAttendees)));
            Assert.Null(await ReadCopyAsync(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(uid)))[..32]));
        }
        finally
        {
            Assert.Equal(HttpStatusCode.NoContent, (await browser.DeleteAsync($"api/v1/calendars/{other.Id}", _token)).StatusCode);
            await LeaveAsync(rig, browser, "plain@rig.test", others);
        }

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(string method, string path, TRequest body, JsonTypeInfo<TRequest> type, JsonTypeInfo<TAnswer> answer)
        {
            using var response = await browser.SendAsync(new(new(method), $"api/v1/{path}") { Content = JsonContent.Create(body, type) }, _token);
            Assert.True(response.IsSuccessStatusCode, $"{method} {path}: {response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
            return (await response.Content.ReadFromJsonAsync(answer, _token))!;
        }

        async Task<ImportResponse> ImportAsync(string file)
        {
            using var response = await browser.PostAsync($"api/v1/calendars/{other.Id}/actions/import?zone=Europe/Berlin", new StringContent(file.ReplaceLineEndings("\r\n"), Encoding.UTF8, "text/calendar"), _token);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
            return (await response.Content.ReadFromJsonAsync(contract.ImportResponse, _token))!;
        }

        // SOGo puts the meeting into the calendar of an attendee on the same server.
        async Task<string?> ReadCopyAsync(string name)
        {
            using var attendee = new HttpClient(RigInstallation.CreateHandler());
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(RigInstallation.Mailcow, $"SOGo/dav/alias%40rig.test/Calendar/personal/{name}.ics"));
            request.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("alias@rig.test:rig-only-Passw0rd")));
            using var response = await attendee.SendAsync(request, _token);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(_token) : null;
        }
    }

    [Fact]
    public async Task An_invitation_that_SOGo_sent_is_answered_and_the_organiser_learns_of_it()
    {
        await using var rig = await RigInstallation.StartAsync(server);
        var others = await rig.ListAppPasswordsAsync("plain@rig.test");
        var (browser, principal) = await SignInAsync(rig, "plain@rig.test");
        using var _ = browser;
        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
        var contract = CowlookJsonContext.Default;
        var (uid, title) = (Guid.NewGuid().ToString("D"), $"Rig invitation {Guid.NewGuid():N}");
        using var organizer = new HttpClient(RigInstallation.CreateHandler()) { BaseAddress = new(RigInstallation.Mailcow, "SOGo/dav/alias%40rig.test/Calendar/personal/") };
        organizer.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("alias@rig.test:rig-only-Passw0rd")));
        await PutAsync("20270602T100000", 0);
        try
        {
            var card = await FindCardAsync(card => card.DisplayStart == "2027-06-02T10:00:00");
            Assert.Equal(("request", "current", true, "needsAction", true), (card.Card.Method, card.Card.State, card.Card.IsInvited, card.Card.MyResponse, card.Card.InformsOrganizer));
            var answered = await AnswerAsync(card.Id, "accepted");
            Assert.Equal(("current", "accepted"), (answered.State, answered.MyResponse));
            Assert.Contains("PARTSTAT=ACCEPTED", await organizer.GetStringAsync($"{uid}.ics", _token), StringComparison.Ordinal);

            // The meeting moves, and SOGo forgets the answer. Giving the same one again has to reach the organiser too.
            await PutAsync("20270603T100000", 1);
            Assert.DoesNotContain("PARTSTAT=ACCEPTED", await organizer.GetStringAsync($"{uid}.ics", _token), StringComparison.Ordinal);
            var second = await FindCardAsync(card => card.DisplayStart == "2027-06-03T10:00:00");
            answered = await AnswerAsync(second.Id, "accepted");
            Assert.Equal(("current", "accepted", "2027-06-03T10:00:00"), (answered.State, answered.MyResponse, answered.DisplayStart));
            Assert.Contains("PARTSTAT=ACCEPTED", await organizer.GetStringAsync($"{uid}.ics", _token), StringComparison.Ordinal);
            Assert.Equal("outdated", (await ReadCardAsync(card.Id)).State);

            // Somebody else goes, and learns of it from SOGo. Then the person goes after all, and nobody else has to.
            await AnswerEventAsync(new("delegated", "UTC", DelegateTo: new("any@rig.test", "Andy")), 200);
            var text = await organizer.GetStringAsync($"{uid}.ics", _token);
            Assert.Contains("PARTSTAT=DELEGATED", text, StringComparison.Ordinal);
            Assert.Contains("any@rig.test", text.Replace("\r\n ", "", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.True(await HasAsync("any@rig.test"));
            await AnswerEventAsync(new("accepted", "UTC"), 200);
            text = await organizer.GetStringAsync($"{uid}.ics", _token);
            Assert.DoesNotContain("DELEGATED", text, StringComparison.Ordinal);
            Assert.False(await HasAsync("any@rig.test"));
            await AnswerEventAsync(new("delegated", "UTC"), 400);
            await AnswerEventAsync(new("accepted", "UTC", DelegateTo: new("any@rig.test")), 400);

            async Task AnswerEventAsync(EventAnswerRequest request, int status)
            {
                using var response = await browser.PostAsJsonAsync($"api/v1/events/{second.Card.EventId}/actions/respond", request, contract.EventAnswerRequest, _token);
                Assert.True((int)response.StatusCode == status, await response.Content.ReadAsStringAsync(_token));
            }

            async Task<bool> HasAsync(string mailbox)
            {
                using var guest = new HttpClient(RigInstallation.CreateHandler());
                guest.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{mailbox}:{RigBrowser.Password}")));
                using var response = await guest.GetAsync(new Uri(RigInstallation.Mailcow, $"SOGo/dav/{Uri.EscapeDataString(mailbox)}/Calendar/personal/{uid}.ics"), _token);
                return response.IsSuccessStatusCode;
            }
        }
        finally
        {
            await organizer.DeleteAsync($"{uid}.ics", _token);
            await LeaveAsync(rig, browser, "plain@rig.test", others);
        }

        async Task PutAsync(string start, int sequence)
        {
            var text = CalendarSamples.Event(uid, title, $";TZID=Europe/Berlin:{start}", $";TZID=Europe/Berlin:{start.Replace("T10", "T11", StringComparison.Ordinal)}",
                $"SEQUENCE:{sequence}", "ORGANIZER:mailto:alias@rig.test", "ATTENDEE;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:plain@rig.test");
            using var response = await organizer.PutAsync($"{uid}.ics", new StringContent(text.ReplaceLineEndings("\r\n"), Encoding.UTF8, "text/calendar"), _token);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
        }

        async Task<(Guid Id, InvitationCard Card)> FindCardAsync(Func<InvitationCard, bool> isWanted)
        {
            for (var attempt = 0; attempt < 60; attempt++)
            {
                // Right after the sign-in no folder is known yet.
                if ((await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items.FirstOrDefault(folder => folder.Role == "inbox") is not { } inbox)
                {
                    await Task.Delay(500, _token);
                    continue;
                }

                using (await browser.PostAsync("api/v1/calendars/actions/refresh", null, _token))
                {
                    using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new(new([inbox.Id]), new(HasInvitation: true, Subject: title)), contract.MessageQuery, _token);
                    foreach (var row in (await response.Content.ReadFromJsonAsync(contract.MessageWindow, _token))!.Items)
                    {
                        if (await ReadCardAsync(row.Message.Id) is var card && isWanted(card))
                        {
                            return (row.Message.Id, card);
                        }
                    }
                }

                await Task.Delay(1000, _token);
            }

            throw new InvalidOperationException("SOGo's invitation did not arrive.");
        }

        async Task<InvitationCard> ReadCardAsync(Guid id) => (await browser.GetFromJsonAsync($"api/v1/messages/{id}/invitation?zone=Europe/Berlin", contract.InvitationCard, _token))!;

        async Task<InvitationCard> AnswerAsync(Guid id, string answer)
        {
            using var response = await browser.PostAsJsonAsync($"api/v1/messages/{id}/invitation/actions/respond", new(answer, "Europe/Berlin"), contract.InvitationAnswerRequest, _token);
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(_token)}");
            return (await response.Content.ReadFromJsonAsync(contract.InvitationCard, _token))!;
        }
    }

    /// <summary>Filters run at delivery, where other rights count than for a mail program.</summary>
    [Fact]
    public async Task A_filter_from_SOGo_delivers_into_the_mailbox_of_a_colleague()
    {
        const string Owner = "plain@rig.test", Reader = "alias@rig.test";
        await using var rig = await RigInstallation.StartAsync(server);
        var contract = CowlookJsonContext.Default;
        var mark = $"{Guid.NewGuid():N}"[..8];
        using var owner = await OpenAsync(Owner);
        using var reader = await OpenAsync(Reader);
        await WaitAsync(async () => (await ListFoldersAsync(owner)).Any(folder => folder.Role == "inbox") && (await ListFoldersAsync(reader)).Any(folder => folder.Role == "inbox"));
        var shared = (await ListFoldersAsync(owner)).Single(folder => folder.Role == "inbox");
        var account = (await ListFoldersAsync(reader)).Single(folder => folder.Role == "inbox").AccountId;
        var before = (await reader.GetFromJsonAsync($"api/v1/accounts/{account}/rules", contract.RuleSetDocument, _token))!;
        var settings = System.Text.Json.JsonElement.Parse($$"""
            {"SOGoSieveFilters":[{"name":"{{mark}}","active":1,"match":"any","rules":[{"field":"subject","operator":"contains","value":"{{mark}}"}],"actions":[{"method":"fileinto","argument":"Shared/{{Owner}}/INBOX"}]}]}
            """);
        try
        {
            // Somebody who is not allowed to hears so before anything is changed.
            Assert.Equal("foreign-folder", Assert.Single((await PreviewAsync()).Filters).Obstacle);
            await SendAsync(owner, HttpMethod.Put, $"folders/{shared.Id}/shares", new(Reader, FolderRightNames.All), contract.FolderShareRequest, contract.FolderShareList);
            using var refreshed = await reader.PostAsync($"api/v1/accounts/{account}/actions/sync", null, _token);
            await WaitAsync(async () => (await ListFoldersAsync(reader)).Any(folder => folder is { IsShared: true, CanDeliver: true, Name: "INBOX" }));

            var preview = await PreviewAsync();
            Assert.Equal((null, null), (Assert.Single(preview.Filters).Obstacle, preview.Filters[0].Detail));
            var result = await SendAsync(reader, HttpMethod.Post, $"accounts/{account}/{Routes.SogoImport}", new(preview.Version, TakesFilters: true, [], settings), contract.SogoImportRequest, contract.SogoImportResult);
            Assert.Equal(1, result.Rules);

            var draft = await ComposeCalls.CreateAsync(reader, new("new"));
            draft = await ComposeCalls.SaveAsync(reader, draft, new(new(null, Reader), [new(null, Reader)], [], [], $"{mark} Disk full", "<p>Hello</p>"));
            await ComposeCalls.WaitAsync(reader, (await ComposeCalls.SendAsync(reader, draft)).Id, SendStates.Done);
            await WaitAsync(async () => (await ListAsync(owner, shared.Id)).Count == 1);
            Assert.Empty(await ListAsync(reader, (await ListFoldersAsync(reader)).Single(folder => folder.Role == "inbox").Id));
        }
        finally
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1/accounts/{account}/rules") { Content = JsonContent.Create(new(before.Items), contract.RuleSetUpdate) };
            request.Headers.TryAddWithoutValidation("If-Match", "*");
            using var restored = await reader.SendAsync(request, _token);
            foreach (var browser in new[] { owner, reader })
            {
                foreach (var folder in (await ListFoldersAsync(browser)).Where(folder => folder is { IsShared: false, Role: "inbox" or "sent" or "trash" or "drafts" }))
                {
                    if (await ListAsync(browser, folder.Id) is { Count: > 0 } letters)
                    {
                        using var deleted = await browser.PostAsJsonAsync("api/v1/messages/batch", new(new(MessageIds: [.. letters.Select(letter => letter.Id)], SourceFolderId: folder.Id), new("delete", IsPermanent: true)),
                            contract.MessageBatchRequest, _token);
                    }
                }
            }

            using var unshared = await owner.DeleteAsync($"api/v1/folders/{shared.Id}/shares?person={Uri.EscapeDataString(Reader)}&scope=folder", _token);
        }

        async Task<HttpClient> OpenAsync(string mailbox)
        {
            var (browser, principal) = await SignInAsync(rig, mailbox);
            browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));
            return browser;
        }

        Task<SogoImport> PreviewAsync() => SendAsync(reader, HttpMethod.Post, $"accounts/{account}/{Routes.SogoImportPreview}", new(settings), contract.SogoImportPreviewRequest, contract.SogoImport);

        async Task<IReadOnlyList<FolderSummary>> ListFoldersAsync(HttpClient browser) => (await browser.GetFromJsonAsync("api/v1/folders", contract.FolderListResponse, _token))!.Items;

        async Task<IReadOnlyList<MessageSummary>> ListAsync(HttpClient browser, Guid folder) =>
            [.. (await SendAsync(browser, HttpMethod.Post, "messages/query", new(new([folder]), new(Subject: mark)), contract.MessageQuery, contract.MessageWindow)).Items.Select(row => row.Message)];

        async Task<TAnswer> SendAsync<TRequest, TAnswer>(HttpClient browser, HttpMethod method, string path, TRequest body, JsonTypeInfo<TRequest> requestType, JsonTypeInfo<TAnswer> answerType)
        {
            using var request = new HttpRequestMessage(method, $"api/v1/{path}") { Content = JsonContent.Create(body, requestType) };
            using var response = await browser.SendAsync(request, _token);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
            return (await response.Content.ReadFromJsonAsync(answerType, _token))!;
        }

        async Task WaitAsync(Func<Task<bool>> condition)
        {
            for (var attempt = 0; !await condition(); attempt++)
            {
                Assert.True(attempt < 120, "It has not happened in time.");
                await Task.Delay(500, _token);
            }
        }
    }

    private async Task SignInAndLeaveAsync(RigInstallation rig, string name)
    {
        var mailbox = $"{name}@rig.test";
        var others = await rig.ListAppPasswordsAsync(mailbox);
        var (browser, principal) = await SignInAsync(rig, mailbox);
        using var _ = browser;
        Assert.Single((await rig.ListAppPasswordsAsync(mailbox)).Except(others));
        var (credential, details) = await rig.Server.Services.InScopeAsync(new PrincipalScope(principal), async services =>
        {
            var account = Assert.Single(await services.GetRequiredService<IAccountRepository>().ListAsync(new(principal), _token));
            var found = await services.GetRequiredService<IBackEndCredentialProvider>().FindAsync(account.Scope, _token);
            return (found!, await services.GetRequiredService<IBroker>().GetMailboxAsync(found!.GrantId, _token));
        });
        Assert.StartsWith("a1 OK", await LogInAsync(credential));
        Assert.Contains(new(mailbox, "ownAddress"), details.Senders);
        Assert.Equal(name == "alias", details.Senders.Contains(new("office@rig.test", "alias")));

        browser.DefaultRequestHeaders.Add(ApiHeaders.Principal, principal.Value.ToString("D"));

        // The same password opens the filters, over STARTTLS, and mailcow's Pigeonhole can do everything the editor offers.
        var accounts = (await browser.GetFromJsonAsync("api/v1/accounts", CowlookJsonContext.Default.AccountListResponse, _token))!.Items;
        var rules = (await browser.GetFromJsonAsync($"api/v1/accounts/{accounts[0].Id}/rules?refresh=true", CowlookJsonContext.Default.RuleSetDocument, _token))!;
        Assert.False(rules.IsStale);
        Assert.Equal((12, 8, true), (rules.Abilities.Conditions.Count, rules.Abilities.Actions.Count, rules.Abilities.PreviousScript));
        await LeaveAsync(rig, browser, mailbox, others);
    }

    /// <summary>
    /// Signs out everywhere and waits until mailcow has deleted the app password. Each one that stays behind makes every later request
    /// for this mailbox slower, because mailcow tries them all.
    /// </summary>
    private async Task LeaveAsync(RigInstallation rig, HttpClient browser, string mailbox, string[] others)
    {
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsync("api/v1/sessions/actions/end-all", null, _token)).StatusCode);
        await rig.Server.Services.GetRequiredService<GrantSynchronizer>().SynchronizeAsync(_token);
        for (var attempt = 0; attempt < 40 && (await rig.ListAppPasswordsAsync(mailbox)).Except(others).Any(); attempt++)
        {
            await Task.Delay(500, _token);
        }

        Assert.Empty((await rig.ListAppPasswordsAsync(mailbox)).Except(others));
    }

    private async Task<(HttpClient Browser, PrincipalId Principal)> SignInAsync(RigInstallation rig, string mailbox)
    {
        var browser = TestUser.OpenAnonymousBrowser(rig.Server);
        using var mailcow = new RigBrowser(RigInstallation.CreateHandler());
        var start = await browser.GetAsync("auth/oauth/mailcow/start", _token);
        browser.DefaultRequestHeaders.Add("Cookie", CookieOf(start, "cowlook-sign-in"));
        var answer = await mailcow.ConfirmAsync(start.Headers.Location!, mailbox);
        Assert.NotNull(answer);
        var back = await browser.GetAsync(answer.PathAndQuery, _token);
        Assert.Equal("/", back.Headers.Location?.OriginalString);
        browser.DefaultRequestHeaders.Remove("Cookie");
        browser.DefaultRequestHeaders.Add("Cookie", CookieOf(back, SessionCookie.InsecureName));
        browser.DefaultRequestHeaders.Add(ApiHeaders.Client, "tests");
        var bootstrap = JsonNode.Parse(await browser.GetStringAsync("api/v1/bootstrap", _token))!;
        Assert.Equal(mailbox, (string)bootstrap["session"]!["principal"]!["name"]!);
        return (browser, new((Guid)bootstrap["session"]!["principal"]!["id"]!));
    }

    private static string CookieOf(HttpResponseMessage response, string name) => Assert.Single(
        response.Headers.GetValues("Set-Cookie"), value => value.StartsWith($"{name}=", StringComparison.Ordinal) && !value.StartsWith($"{name}=;", StringComparison.Ordinal))
        .Split(';')[0];

    private async Task<string> LogInAsync(BackEndCredential credential)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(RigInstallation.Mailcow.Host, 993, _token);
        await using var stream = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
        await stream.AuthenticateAsClientAsync(RigInstallation.CreateTls(), _token);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await reader.ReadLineAsync(_token);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"a1 LOGIN \"{credential.UserName}\" \"{credential.Password}\"\r\n"), _token);
        while (await reader.ReadLineAsync(_token) is { } line)
        {
            if (line.StartsWith("a1 ", StringComparison.Ordinal))
            {
                return line;
            }
        }

        return "";
    }
}
