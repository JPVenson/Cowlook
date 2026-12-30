using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Core.Repositories;
using Cowlook.Cryptography.Tests;
using Cowlook.Persistence;
using Cowlook.Server.Services.Compose;
using Cowlook.Server.Services.Keys;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;
using static Cowlook.Integration.Tests.ComposeCalls;

namespace Cowlook.Integration.Tests;

/// <summary>Signing and encrypting what somebody writes. Nothing may ever leave with less protection than was asked for (specs/ui-03, section 10.5).</summary>
public sealed class SealedMailTests(CowlookServer server)
{
    private const string Passphrase = "correct horse";
    private const string Secret = "The harbour gate opens at nine";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly IKeyLibrary _library = server.Services.GetRequiredService<IKeyLibrary>();
    private readonly IMessageProtector _protector = server.Services.GetRequiredService<IMessageProtector>();

    [Fact]
    public async Task A_message_leaves_signed_and_encrypted()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var (own, ann) = (await CreateOwnAsync(browser, user.Address), await KnowAsync(browser, "ann@example.org"));
        var check = await CheckAsync(browser, user.Address, "Ann@example.org", "bob@example.org");
        Assert.Equal(("openpgp", own.Id, true, true), (check.Kind, check.SigningKeyId, check.IsUnlocked, check.CanEncrypt));
        Assert.Equal(["bob@example.org"], check.Missing);
        Assert.Equal(["Ann@example.org"], check.Unconfirmed);

        var draft = await CreateAsync(browser, new("new"));
        await UploadAsync(browser, draft.Id, "plan.txt", "text/plain", Encoding.UTF8.GetBytes("secret plan"));
        draft = await SaveAsync(browser, draft, new(new("Me", user.Address), [new("Ann", "ann@example.org")], [], [], "Plans", $"<p>{Secret}</p>", Signs: true, Encrypts: true));
        Assert.Equal((true, true), (draft.Signs, draft.Encrypts));
        Assert.Contains(Secret, draft.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, await ReadStoredAsync(user, draft.Id), StringComparison.Ordinal);

        // The copy in the mailbox is for the writer alone.
        using (var stored = await browser.PostAsync($"api/v1/drafts/{draft.Id}/actions/store-copy", null, _token))
        {
            Assert.True(stored.IsSuccessStatusCode, await stored.Content.ReadAsStringAsync(_token));
        }

        var copy = Assert.Single(await ReadFolderAsync(user, "Drafts"));
        Assert.DoesNotContain(Secret, copy, StringComparison.Ordinal);
        Assert.Contains("X-Cowlook-Draft: ", copy, StringComparison.Ordinal);

        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        Assert.DoesNotContain(Secret, data, StringComparison.Ordinal);
        Assert.DoesNotContain("Plans", data, StringComparison.Ordinal);
        Assert.Contains("Subject: [...]", data, StringComparison.Ordinal);
        var (opened, readable) = await OpenAsync(data, ann, own.Fingerprint, browser);
        Assert.Equal("Plans", readable.Subject);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid, own.Fingerprint), (opened.Encryption, Assert.Single(opened.Signatures).State, opened.Signatures[0].Signer!.Fingerprint));
        Assert.Contains(Secret, readable.HtmlBody, StringComparison.Ordinal);
        Assert.Equal("plan.txt", Assert.Single(readable.Attachments).ContentDisposition!.FileName);

        // The recipient learns the key of the sender, and the sender can read the copy in Sent.
        Assert.Contains("Autocrypt: addr=", data, StringComparison.Ordinal);
        await user.SynchronizeAsync(server);
        var sent = await FindFirstAsync(browser, "sent");
        var body = await GetAsync(browser, $"messages/{sent.Id}/body", Contract.MessageBody);
        Assert.Equal(("opened", "confirmed"), (body.Info.Protection!.Encryption, Assert.Single(body.Info.Protection.Signatures).Verdict));
        Assert.Contains(Secret, body.Text, StringComparison.Ordinal);

        // Whoever opens it learns the real subject, and answers under it.
        Assert.Equal(("[...]", "Plans", false), (sent.Subject, body.Info.Protection.Subject, sent.HasAttachments));
        var answer = await CreateAsync(browser, new("forward", sent.Id));
        Assert.Equal(("FW: Plans", true), (answer.Subject, answer.Encrypts));
        Assert.DoesNotContain("Plans", await ReadStoredAsync(user, answer.Id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_learns_of_the_hidden_recipients_of_an_encrypted_message()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        await CreateOwnAsync(browser, user.Address);
        var (ann, eve, kim) = (await KnowAsync(browser, "ann@example.org"), await KnowAsync(browser, "eve@example.org"), await KnowAsync(browser, "kim@example.org"));
        var content = new DraftContent(new(null, user.Address), [new(null, "ann@example.org")], [], [new(null, "eve@example.org"), new(null, "Ann@example.org"), new(null, "kim@example.org")], "Quiet", $"<p>{Secret}</p>", Encrypts: true);
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), content);

        // Taken back in time, nobody gets anything, and nothing stays behind.
        var item = await SendAsync(browser, draft, undoSeconds: 60);
        Assert.Equal(("ann@example.org", "[...]", false), (Assert.Single(item.Recipients), item.Subject, item.IsHiddenCopy));
        Assert.Single((await GetAsync(browser, "outbox", Contract.OutboxList)).Items);
        var spool = server.Services.GetRequiredService<ComposeFiles>().SpoolPath;
        Assert.Equal(3, await CountAsync());
        using (var canceled = await browser.PostAsync($"api/v1/outbox/{item.Id}/actions/cancel", null, _token))
        {
            canceled.EnsureSuccessStatusCode();
        }

        Assert.Equal(0, await CountAsync());
        Assert.False(File.Exists(Path.Combine(spool, $"{item.Id:N}.eml")));

        // Then for good: one message for Ann and one for each of the others, all the same letter.
        draft = await GetAsync(browser, $"drafts/{draft.Id}", Contract.Draft);
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        for (var attempt = 0; attempt < 100 && server.Submission.Received.Count(message => message.From == user.Address) < 3; attempt++)
        {
            await Task.Delay(100, _token);
        }

        var received = server.Submission.Received.Where(message => message.From == user.Address).OrderBy(message => message.Recipients[0], StringComparer.Ordinal).ToArray();
        Assert.Equal(["ann@example.org", "eve@example.org", "kim@example.org"], received.Select(message => Assert.Single(message.Recipients)));
        foreach (var (message, reader, stranger) in new[] { (received[0], ann, eve), (received[1], eve, ann), (received[2], kim, eve) })
        {
            Assert.DoesNotContain("eve@", message.Data, StringComparison.Ordinal);
            Assert.DoesNotContain("kim@", message.Data, StringComparison.Ordinal);
            var (opened, readable) = await OpenAsync(message.Data, reader, null, browser);
            Assert.Equal((EncryptionState.Opened, "Quiet", "ann@example.org"), (opened.Encryption, readable.Subject, Assert.Single(readable.To.Mailboxes).Address));
            Assert.Empty(readable.Bcc);
            Assert.Equal(EncryptionState.NoKey, (await OpenAsync(message.Data, stranger, null, browser)).Opened.Encryption);
        }

        Assert.Single(received.Select(message => MimeMessage.Load(new MemoryStream(Encoding.Latin1.GetBytes(message.Data)), _token).MessageId).Distinct());

        // The copy of the sender names everybody, once.
        await user.SynchronizeAsync(server);
        Assert.Single(await ReadFolderAsync(user, "Sent"));
        Assert.Equal(3, (await GetAsync(browser, $"messages/{(await FindFirstAsync(browser, "sent")).Id}/body", Contract.MessageBody)).Message.Bcc.Count);
        Assert.Equal(0, await CountAsync());

        // Only hidden recipients: one of them gets the message itself.
        draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), content with { To = [], Bcc = [new(null, "eve@example.org"), new(null, "kim@example.org")] });
        Assert.Equal(["eve@example.org"], (await SendAsync(browser, draft, undoSeconds: 60)).Recipients);

        // Twenty copies are the most.
        draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), content with { Bcc = [.. Enumerable.Range(1, 21).Select(number => new MailAddress(null, $"p{number}@example.org"))] });
        await RefuseAsync(browser, draft, ProblemCodes.HiddenRecipients, null);

        Task<int> CountAsync() => server.Services.InScopeAsync(user.Scope, async services =>
        {
            var open = await services.GetRequiredService<IOutboxRepository>().ListAsync(user.Scope, DateTimeOffset.MinValue, _token);
            return open.Count(operation => File.Exists(Path.Combine(spool, $"{operation.Id:N}.eml")));
        });
    }

    [Fact]
    public async Task A_hidden_recipient_who_is_refused_does_not_bring_the_draft_back()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        await CreateOwnAsync(browser, user.Address);
        await KnowAsync(browser, "ann@example.org");
        await KnowAsync(browser, "someone@nobody.test");
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), new(new(null, user.Address), [new(null, "ann@example.org")], [], [new(null, "someone@nobody.test")], "Quiet", $"<p>{Secret}</p>", Encrypts: true));
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        OutboxItem? copy = null;
        for (var attempt = 0; attempt < 100 && copy is null; attempt++)
        {
            await Task.Delay(100, _token);
            copy = (await GetAsync(browser, "outbox", Contract.OutboxList)).Items.FirstOrDefault(item => item is { IsHiddenCopy: true, State: SendStates.Failed });
        }

        Assert.Equal((ProblemCodes.RecipientRefused, "someone@nobody.test"), (copy!.Problem, Assert.Single(copy.Recipients)));
        Assert.Empty((await GetAsync(browser, "drafts", Contract.DraftList)).Items);
    }

    [Fact]
    public async Task A_signed_message_can_be_read_by_everybody()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var own = await CreateOwnAsync(browser, user.Address);
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new", Signs: true)), new(new(null, user.Address), [new(null, "ann@example.org")], [], [new(null, "hidden@example.org")], "Open", $"<p>{Secret}</p>", Signs: true));
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        Assert.DoesNotContain("hidden@example.org", data, StringComparison.Ordinal);
        var parsed = await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token);
        Assert.Contains(Secret, parsed.HtmlBody, StringComparison.Ordinal);
        Assert.Equal(SignatureState.Valid, Assert.Single((await OpenAsync(data, Make("x@example.org"), own.Fingerprint, browser)).Opened.Signatures).State);
    }

    [Fact]
    public async Task Certificates_of_a_trusted_authority_need_no_confirmation()
    {
        var authority = new TestAuthority();
        await using var host = server.StartAnother(await server.CreateDatabaseAsync()).WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<ICertificateAuthorities>(authority)));
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using (var imported = await browser.PostAsJsonAsync("api/v1/keys", new(authority.Issue("Me", user.Address), TestAuthority.Password, Passphrase), Contract.KeyImportRequest, _token))
        {
            Assert.True(imported.IsSuccessStatusCode, await imported.Content.ReadAsStringAsync(_token));
        }

        var library = host.Services.GetRequiredService<IKeyLibrary>();
        var ann = Assert.Single(library.ReadPairs(authority.Issue("Ann", "ann@example.org"), TestAuthority.Password));
        using (var known = await browser.PostAsJsonAsync("api/v1/keys", new(library.ExportPublic(KeyKinds.SecureMime, ann.Description.PublicData)), Contract.KeyImportRequest, _token))
        {
            known.EnsureSuccessStatusCode();
        }

        var check = await CheckAsync(browser, user.Address, "ann@example.org");
        Assert.Equal(("smime", true, 0, 0), (check.Kind, check.CanEncrypt, check.Missing.Count, check.Unconfirmed.Count));
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), new(new("Me", user.Address), [new("Ann", "ann@example.org")], [], [], "Certified", $"<p>{Secret}</p>", Signs: true, Encrypts: true));
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        Assert.DoesNotContain(Secret, data, StringComparison.Ordinal);
        Assert.Contains("application/pkcs7-mime", data, StringComparison.Ordinal);
        using var readable = new MemoryStream();
        var opened = await host.Services.GetRequiredService<IMessageProtector>().OpenAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), new([ToOwn(ann)], (_, _) => Task.FromResult<byte[]?>(null)), readable, _token);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid, true), (opened.Encryption, Assert.Single(opened.Signatures).State, opened.Signatures[0].IsTrusted));
        Assert.Contains(Secret, (await MimeMessage.LoadAsync(new MemoryStream(readable.ToArray()), _token)).HtmlBody, StringComparison.Ordinal);

        // Ann answers. Her certificate comes with the signature and can be kept, and the authority vouches for it.
        var letter = MailServer.Letter("Signed", from: "Clara <clara@example.org>");
        var clara = Assert.Single(library.ReadPairs(authority.Issue("Clara", "clara@example.org"), TestAuthority.Password));
        await user.DeliverAsync(host, "INBOX", await SealAsync(letter, new(KeyKinds.SecureMime, ToOwn(clara), [])));
        var message = await FindFirstAsync(browser, "inbox");
        var protection = (await GetAsync(browser, $"messages/{message.Id}/body", Contract.MessageBody)).Info.Protection!;
        Assert.Equal(("confirmed", "Harbour Trust", true), (Assert.Single(protection.Signatures).Verdict, protection.Signatures[0].Issuer, protection.BringsKey));
        using var added = await browser.PostAsJsonAsync("api/v1/keys/actions/from-message", new(message.Id), Contract.KeyMessageRequest, _token);
        added.EnsureSuccessStatusCode();
        Assert.Equal((0, 0), (await CheckAsync(browser, user.Address, "clara@example.org")) is var second ? (second.Missing.Count, second.Unconfirmed.Count) : default);
    }

    [Fact]
    public async Task Whatever_is_missing_stops_the_message()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var content = new DraftContent(new(null, user.Address), [new(null, "ann@example.org")], [], [], "Plans", $"<p>{Secret}</p>", Encrypts: true);

        // No key at all, then none of the recipient, then none of a hidden recipient, then a locked key.
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), content);
        await RefuseAsync(browser, draft, ProblemCodes.KeyMissing, user.Address);
        var own = await CreateOwnAsync(browser, user.Address);
        await RefuseAsync(browser, draft, ProblemCodes.KeyMissing, "ann@example.org");
        await KnowAsync(browser, "ann@example.org");
        draft = await SaveAsync(browser, draft, content with { Bcc = [new(null, "hidden@example.org")] });
        await RefuseAsync(browser, draft, ProblemCodes.KeyMissing, "hidden@example.org");
        using (var locked = await browser.PostAsync($"api/v1/keys/{own.Id}/actions/lock", null, _token))
        {
            locked.EnsureSuccessStatusCode();
        }

        draft = await SaveAsync(browser, draft, content with { Signs = true });
        await RefuseAsync(browser, draft, ProblemCodes.KeyLocked, own.Id.ToString());
        Assert.Empty((await GetAsync(browser, "outbox", Contract.OutboxList)).Items);
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);

        // Without a signature a locked key is no obstacle.
        draft = await SaveAsync(browser, draft, content);
        await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
        Assert.DoesNotContain(Secret, Assert.Single(server.Submission.Received, message => message.From == user.Address).Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_worker_never_builds_a_protected_message_by_itself()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        await CreateOwnAsync(browser, user.Address);
        await KnowAsync(browser, "ann@example.org");
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), new(new(null, user.Address), [new(null, "ann@example.org")], [], [], "Lost", $"<p>{Secret}</p>", Signs: true, Encrypts: true));
        var item = await SendAsync(browser, draft, undoSeconds: 60);
        var path = server.Services.GetRequiredService<ComposeFiles>().PathOfMessage(item.Id);
        Assert.DoesNotContain(Secret, await File.ReadAllTextAsync(path, _token), StringComparison.Ordinal);

        // As if the disk had lost it. The person gets the draft back, and nobody gets a message.
        File.Delete(path);
        await RescheduleAsync(browser, item.Id, null);
        for (var attempt = 0; attempt < 100 && item.State != SendStates.Failed; attempt++)
        {
            await Task.Delay(100, _token);
            item = (await GetAsync(browser, "outbox", Contract.OutboxList)).Items.Single(other => other.Id == item.Id);
        }

        Assert.Equal((SendStates.Failed, ProblemCodes.KeyLocked), (item.State, item.Problem));
        Assert.DoesNotContain(server.Submission.Received, message => message.From == user.Address);
        Assert.Null((await GetAsync(browser, $"drafts/{draft.Id}", Contract.Draft)).LockedBy);
    }

    [Fact]
    public async Task A_message_that_leaves_at_another_time_says_so()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var own = await CreateOwnAsync(browser, user.Address);
        var draft = await SaveAsync(browser, await CreateAsync(browser, new("new")), new(new(null, user.Address), [new(null, "ann@example.org")], [], [], "Later", $"<p>{Secret}</p>", Signs: true));
        using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0, DateTimeOffset.UtcNow.AddDays(3)), Contract.SendRequest, _token);
        var item = (await response.Content.ReadFromJsonAsync(Contract.OutboxItem, _token))!;
        await RescheduleAsync(browser, item.Id, null);
        await WaitAsync(browser, item.Id, SendStates.Done);
        var data = Assert.Single(server.Submission.Received, message => message.From == user.Address).Data;
        var date = (await MimeMessage.LoadAsync(new MemoryStream(Encoding.Latin1.GetBytes(data)), _token)).Date;
        Assert.InRange(date, DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(SignatureState.Valid, Assert.Single((await OpenAsync(data, Make("x@example.org"), own.Fingerprint, browser)).Opened.Signatures).State);
    }

    [Fact]
    public async Task An_answer_to_an_encrypted_message_is_encrypted_as_well()
    {
        var ben = Make("ben@example.org");
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var own = await CreateOwnAsync(browser, user.Address);
        var letter = MailServer.Letter("Plans");
        letter.Body = new Multipart("mixed")
        {
            new TextPart("html") { Text = $"<p>{Secret}</p>" },
            new MimePart("text", "plain") { FileName = "Plan.txt", ContentDisposition = new(ContentDisposition.Attachment), Content = new MimeContent(new MemoryStream(Encoding.UTF8.GetBytes("secret plan"))) }
        };
        var publicOwn = await GetAsync(browser, $"keys/{own.Id}/public", Contract.KeyFile);
        Assert.Equal($"{user.Address}.public.asc", publicOwn.Name);
        var autocrypt = _library.WriteAutocrypt(ben.Description.PublicData, "ben@example.org", DateTimeOffset.UtcNow.AddSeconds(2));
        await user.DeliverAsync(server, "INBOX", await SealAsync(letter, new(KeyKinds.OpenPgp, ToOwn(ben), [Assert.Single(_library.ReadPublic(publicOwn.Content)).PublicData], autocrypt)));
        var message = await FindFirstAsync(browser, "inbox");

        // The message brings the key of its sender along.
        Assert.True((await GetAsync(browser, $"messages/{message.Id}/body", Contract.MessageBody)).Info.Protection!.BringsKey);
        using (var added = await browser.PostAsJsonAsync("api/v1/keys/actions/from-message", new(message.Id), Contract.KeyMessageRequest, _token))
        {
            Assert.Contains((await added.Content.ReadFromJsonAsync(Contract.KeyList, _token))!.Items, key => key is { IsOwn: false, IsConfirmed: false } && key.Fingerprint == ben.Description.Fingerprint);
        }

        var protection = (await GetAsync(browser, $"messages/{message.Id}/body", Contract.MessageBody)).Info.Protection!;
        Assert.Equal((false, "unconfirmed"), (protection.BringsKey, Assert.Single(protection.Signatures).Verdict));

        foreach (var mode in new[] { "reply", "forward" })
        {
            var draft = await CreateAsync(browser, new(mode, message.Id));
            Assert.True(draft.Encrypts);
            Assert.Contains(Secret, draft.Html, StringComparison.Ordinal);
            Assert.DoesNotContain(Secret, await ReadStoredAsync(user, draft.Id), StringComparison.Ordinal);
            draft = await SaveAsync(browser, draft, ContentOf(draft) with { To = [new(null, "ben@example.org")] });
            await WaitAsync(browser, (await SendAsync(browser, draft)).Id, SendStates.Done);
            var data = server.Submission.Received.Last(sent => sent.From == user.Address).Data;
            Assert.DoesNotContain(Secret, data, StringComparison.Ordinal);
            var (_, readable) = await OpenAsync(data, ben, own.Fingerprint, browser);
            Assert.Contains(Secret, readable.HtmlBody, StringComparison.Ordinal);
            Assert.Equal(mode == "forward" ? ["Plan.txt"] : [], readable.Attachments.Select(file => file.ContentDisposition!.FileName!));
        }
    }

    [Fact]
    public async Task A_message_attached_to_another_one_opens_too()
    {
        var ben = Make("ben@example.org");
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        var own = await CreateOwnAsync(browser, user.Address);
        var mine = Assert.Single(_library.ReadPublic((await GetAsync(browser, $"keys/{own.Id}/public", Contract.KeyFile)).Content)).PublicData;
        var inner = MailServer.Letter("Inside", Secret);
        var around = MailServer.Letter("Around");
        around.Body = new Multipart("mixed") { new TextPart("plain") { Text = "See below" }, new MessagePart("rfc822", await SealAsync(inner, new(KeyKinds.OpenPgp, ToOwn(ben), [mine]))) };
        await user.DeliverAsync(server, "INBOX", around);
        var message = await FindFirstAsync(browser, "inbox");
        var part = Assert.Single((await GetAsync(browser, $"messages/{message.Id}/body", Contract.MessageBody)).Attachments);
        var attached = await GetAsync(browser, $"messages/{message.Id}/parts/{part.PartId}/message", Contract.AttachedMessage);
        Assert.Equal(("opened", "unknownKey"), (attached.Info.Protection!.Encryption, Assert.Single(attached.Info.Protection.Signatures).Verdict));
        Assert.Contains(Secret, attached.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_directory_of_a_domain_is_asked_for_exactly_one_address()
    {
        // The example of the specification of the directory.
        Assert.Equal(["https://openpgpkey.example.org/.well-known/openpgpkey/example.org/hu/iy9q119eutrkn8s1mk4r39qejnbu3n5q?l=Joe.Doe", "https://example.org/.well-known/openpgpkey/hu/iy9q119eutrkn8s1mk4r39qejnbu3n5q?l=Joe.Doe"],
            KeyDirectoryClient.AddressesOf("Joe.Doe@Example.ORG").Select(address => address.AbsoluteUri));
        var ann = Make("ann@example.org");
        await using var directory = await WebServer.StartAsync(async http =>
        {
            http.Response.StatusCode = http.Request.Path.Value!.StartsWith("/.well-known/openpgpkey/hu/", StringComparison.Ordinal) ? 200 : 404;
            await http.Response.Body.WriteAsync(ann.Description.PublicData);
        });
        using var client = new KeyDirectoryClient([], [], directory.Address);
        Assert.Equal(ann.Description.PublicData.ToArray(), await client.FindAsync("ann@example.org", _token));
        Assert.Equal(2, directory.Requests.Count);

        // Nothing inside of the network is ever reached.
        using var guarded = new KeyDirectoryClient([], []);
        Assert.Null(await guarded.FindAsync("ann@localhost", _token));
    }

    private KeyPair Make(string address) => _library.Create(address[..address.IndexOf('@', StringComparison.Ordinal)], address, DateTimeOffset.UtcNow, null);

    private static OwnKey ToOwn(KeyPair pair) => new(Guid.CreateVersion7(), pair.Description.Kind, pair.Description.PublicData, pair.Secret);

    private async Task<KeyInfo> CreateOwnAsync(HttpClient browser, string address)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/keys/actions/create", new("Me", address, Passphrase), Contract.KeyCreateRequest, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.KeyList, _token))!.Items.Single(key => key.IsOwn);
    }

    /// <summary>Somebody else with a key, whose public half this person has.</summary>
    private async Task<KeyPair> KnowAsync(HttpClient browser, string address)
    {
        var pair = Make(address);
        using var response = await browser.PostAsJsonAsync("api/v1/keys", new(pair.Description.PublicData.ToArray()), Contract.KeyImportRequest, _token);
        response.EnsureSuccessStatusCode();
        return pair;
    }

    private async Task<KeyCheckKind> CheckAsync(HttpClient browser, string from, params string[] recipients)
    {
        using var response = await browser.PostAsJsonAsync("api/v1/keys/query", new(from, recipients), Contract.KeyCheckRequest, _token);
        return Assert.Single((await response.Content.ReadFromJsonAsync(Contract.KeyCheck, _token))!.Kinds);
    }

    private async Task RefuseAsync(HttpClient browser, Draft draft, string code, string? detail)
    {
        using var response = await browser.PostAsJsonAsync($"api/v1/drafts/{draft.Id}/actions/send", new(draft.Etag, 0), Contract.SendRequest, _token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync(Contract.Problem, _token))!;
        Assert.Equal((code, detail), (problem.Code, problem.Detail));
    }

    private async Task RescheduleAsync(HttpClient browser, Guid id, DateTimeOffset? at)
    {
        using var response = await browser.PostAsJsonAsync($"api/v1/{Routes.Outbox}/{id}/{Routes.OutboxReschedule}", new(at), Contract.OutboxReschedule, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
    }

    private Task<string> ReadStoredAsync(TestUser user, Guid draft) => server.Services.InScopeAsync(user.Scope, async services =>
        await services.GetRequiredService<CowlookDbContext>().Drafts.AsNoTracking().SingleAsync(row => row.Id == draft, _token) is var row ? $"{row.Subject}\n{row.Html}" : "");

    private async Task<IReadOnlyList<string>> ReadFolderAsync(TestUser user, string name)
    {
        using var client = await server.Mail.OpenAsync(user.Address);
        var folder = await client.GetFolderAsync(name, _token);
        await folder.OpenAsync(MailKit.FolderAccess.ReadOnly, _token);
        var result = new List<string>();
        for (var index = 0; index < folder.Count; index++)
        {
            using var stream = await folder.GetStreamAsync(index, _token);
            result.Add(await new StreamReader(stream).ReadToEndAsync(_token));
        }

        return result;
    }

    private async Task<MimeMessage> SealAsync(MimeMessage letter, SealOptions options)
    {
        using var source = new MemoryStream();
        await letter.WriteToAsync(source, _token);
        using var target = new MemoryStream();
        await _protector.SealAsync(source, options, target, _token);
        return await MimeMessage.LoadAsync(new MemoryStream(target.ToArray()), _token);
    }

    /// <summary>Opens a message as its recipient, who knows the key of the sender.</summary>
    private async Task<(OpenedMessage Opened, MimeMessage Readable)> OpenAsync(string data, KeyPair recipient, string? sender, HttpClient browser)
    {
        var key = (await GetAsync(browser, "keys", Contract.KeyList)).Items.SingleOrDefault(item => item.Fingerprint == sender);
        var known = key is null ? null : Assert.Single(_library.ReadPublic((await GetAsync(browser, $"keys/{key.Id}/public", Contract.KeyFile)).Content)).PublicData.ToArray();
        using var readable = new MemoryStream();
        var source = new MemoryStream(Encoding.Latin1.GetBytes(data));
        var opened = await _protector.OpenAsync(source, new([ToOwn(recipient)], (_, _) => Task.FromResult<byte[]?>(known)), readable, _token);
        return (opened, await MimeMessage.LoadAsync(new MemoryStream(opened.HasNewContent ? readable.ToArray() : Encoding.Latin1.GetBytes(data)), _token));
    }
}
