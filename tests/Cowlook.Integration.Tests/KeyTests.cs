using System.Net;
using System.Net.Http.Json;
using System.Text;
using Cowlook.Contracts;
using Cowlook.Core.Cryptography;
using Cowlook.Server.Services.Keys;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Xunit;

namespace Cowlook.Integration.Tests;

/// <summary>Signed and encrypted mail, from the mailbox to the browser (specs/ui-02, section 9.11).</summary>
public sealed class KeyTests(CowlookServer server)
{
    private const string Passphrase = "correct horse";
    private static readonly CowlookJsonContext Contract = CowlookJsonContext.Default;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly IKeyLibrary _library = server.Services.GetRequiredService<IKeyLibrary>();

    [Fact]
    public async Task Everybody_finds_a_published_key_by_the_mailbox_it_belongs_to()
    {
        var user = await TestUser.SignInAsync(server);
        using var browser = user.OpenBrowser(server);
        using var stranger = server.CreateClient();
        var name = KeyDirectoryName.Of(user.Address);
        var place = $".well-known/openpgpkey/{name.Domain}/hu/{name.Hash}?l=whatever";
        var own = await CreateAsync(browser, user.Address);
        Assert.Equal((user.Address, false), (Assert.Single(own.PublishableAddresses), own.IsPublished));
        Assert.Equal(HttpStatusCode.NotFound, await AskAsync(place));

        var published = (await SendAsync(browser, "PATCH", $"keys/{own.Id}", """{"isPublished":true}""")).Items.Single(key => key.Id == own.Id);
        Assert.True(published.IsPublished);
        using (var answer = await stranger.GetAsync(place, _token))
        {
            Assert.Equal((HttpStatusCode.OK, "application/octet-stream", "*"), (answer.StatusCode, answer.Content.Headers.ContentType!.MediaType, Assert.Single(answer.Headers.GetValues("Access-Control-Allow-Origin"))));
            var found = Assert.Single(_library.ReadPublic(await answer.Content.ReadAsByteArrayAsync(_token)));
            Assert.Equal((own.Fingerprint, user.Address.ToLowerInvariant()), (found.Fingerprint, Assert.Single(found.Addresses)));
        }

        Assert.Equal(HttpStatusCode.OK, await AskAsync($".well-known/openpgpkey/{name.Domain}/policy"));
        Assert.Equal(HttpStatusCode.NotFound, await AskAsync($".well-known/openpgpkey/example.org/hu/{name.Hash}"));

        // Confirming, or reading the public half once more, changes nothing about it.
        await SendAsync(browser, "PATCH", $"keys/{own.Id}", """{"isConfirmed":true}""");
        Assert.Equal(HttpStatusCode.OK, await AskAsync(place));

        // Nobody speaks for an address that is not a mailbox of theirs, and nobody publishes the key of somebody else.
        var pretended = await CreateAsync(browser, "director@example.test");
        Assert.Empty(pretended.PublishableAddresses);
        using (var refused = await browser.PatchAsync($"api/v1/keys/{pretended.Id}", new StringContent("""{"isPublished":true}""", Encoding.UTF8, "application/json"), _token))
        {
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        await SendAsync(browser, "PATCH", $"keys/{own.Id}", """{"isPublished":false}""");
        Assert.Equal(HttpStatusCode.NotFound, await AskAsync(place));
        await SendAsync(browser, "PATCH", $"keys/{own.Id}", """{"isPublished":true}""");
        await SendAsync(browser, "DELETE", $"keys/{own.Id}", null);
        Assert.Equal(HttpStatusCode.NotFound, await AskAsync(place));

        async Task<HttpStatusCode> AskAsync(string address)
        {
            using var answer = await stranger.GetAsync(address, _token);
            return answer.StatusCode;
        }
    }

    [Fact]
    public async Task There_is_no_directory_of_keys_unless_the_operator_wants_one()
    {
        await using var host = server.StartAnother(await server.CreateDatabaseAsync(), null, ("Cowlook:Publishing:Keys", "false"));
        var user = await TestUser.SignInAsync(host);
        using var browser = user.OpenBrowser(host);
        using var stranger = host.CreateClient();
        Assert.Empty((await CreateAsync(browser, user.Address)).PublishableAddresses);
        using var policy = await stranger.GetAsync($".well-known/openpgpkey/{KeyDirectoryName.Of(user.Address).Domain}/policy", _token);
        Assert.Equal(HttpStatusCode.NotFound, policy.StatusCode);
    }

    [Fact]
    public async Task An_encrypted_message_opens_with_the_passphrase_only()
    {
        var (me, ben) = (Make("me@example.test"), Make("ben@example.org"));
        var user = await TestUser.SignInAsync(server, await SealAsync(me, ben));
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        Assert.Equal(("openpgp", "noKey"), await StateAsync(browser, id));

        var file = Convert.ToBase64String(_library.Export(me.Description.Kind, me.Description.PublicData, me.Secret, "of the file"));
        await RefuseAsync(browser, "keys", $$"""{"file":"{{file}}","password":"another","passphrase":"{{Passphrase}}"}""", ProblemCodes.PassphraseWrong);
        await RefuseAsync(browser, "keys", $$"""{"file":"{{Convert.ToBase64String("no key"u8)}}","password":"","passphrase":"{{Passphrase}}"}""", ProblemCodes.KeyUnusable);
        var own = Assert.Single((await SendAsync(browser, "POST", "keys", $$"""{"file":"{{file}}","password":"of the file","passphrase":"{{Passphrase}}"}""")).Items);
        Assert.Equal((true, true, me.Description.Fingerprint), (own.IsOwn, own.IsUnlocked, own.Fingerprint));

        // Whoever has just added the key can read at once. The text is there, its picture from the Internet never is.
        var body = await ReadAsync(browser, id, "?remote=true");
        Assert.Contains("harbour at night", body.Text, StringComparison.Ordinal);
        Assert.Equal((1, false, "opened"), (body.Info.RemoteImages, body.Info.AreRemoteImagesShown, body.Info.Protection!.Encryption));
        Assert.Equal("unknownKey", Assert.Single(body.Info.Protection.Signatures).Verdict);
        var plan = Assert.Single(body.Attachments);
        Assert.Equal("Plan.txt", plan.Name);
        Assert.Equal("secret plan", await browser.GetStringAsync($"api/v1/messages/{id}/parts/{plan.PartId}", _token));
        using (var raw = await browser.GetAsync($"api/v1/messages/{id}/raw", _token))
        {
            Assert.Contains("BEGIN PGP MESSAGE", await raw.Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        }

        // With the key of the sender the signature can be judged. Nobody has confirmed that it is genuine yet.
        var known = (await SendAsync(browser, "POST", "keys", $$"""{"file":"{{Convert.ToBase64String(ben.Description.PublicData.Span)}}"}""")).Items.Single(key => !key.IsOwn);
        var signature = Assert.Single((await ReadAsync(browser, id)).Info.Protection!.Signatures);
        Assert.Equal(("unconfirmed", "ben@example.org", known.Fingerprint), (signature.Verdict, signature.Address, signature.Fingerprint));
        await SendAsync(browser, "PATCH", $"keys/{known.Id}", """{"isConfirmed":true}""");
        Assert.Equal("confirmed", Assert.Single((await ReadAsync(browser, id)).Info.Protection!.Signatures).Verdict);

        // Another window signs in on its own, and a locked key is locked here too.
        using var second = (await user.SignInAgainAsync(server)).OpenBrowser(server);
        Assert.Equal(("openpgp", "locked"), await StateAsync(second, id));
        await SendAsync(browser, "POST", $"keys/{own.Id}/actions/lock", "{}");
        var locked = await ReadAsync(browser, id);
        Assert.Equal(("locked", own.Id), (locked.Info.Protection!.Encryption, Assert.Single(locked.Info.Protection.KeyIds)));
        Assert.DoesNotContain("harbour at night", locked.Html + locked.Text, StringComparison.Ordinal);
        using (var part = await browser.GetAsync($"api/v1/messages/{id}/parts/{plan.PartId}", _token))
        {
            Assert.DoesNotContain("secret plan", await part.Content.ReadAsStringAsync(_token), StringComparison.Ordinal);
        }

        await RefuseAsync(browser, $"keys/{own.Id}/actions/unlock", """{"passphrase":"wrong horse"}""", ProblemCodes.PassphraseWrong);
        await SendAsync(browser, "POST", $"keys/{own.Id}/actions/unlock", $$"""{"passphrase":"{{Passphrase}}"}""");
        Assert.Equal(("openpgp", "opened"), await StateAsync(browser, id));

        // A copy for another program has the same key under the same passphrase.
        using var exported = await browser.PostAsJsonAsync($"api/v1/keys/{own.Id}/actions/export", new(Passphrase), Contract.KeyPassphrase, _token);
        var copy = (await exported.Content.ReadFromJsonAsync(Contract.KeyFile, _token))!;
        Assert.Equal("me@example.test.asc", copy.Name);
        Assert.Equal(own.Fingerprint, Assert.Single(_library.ReadPairs(copy.Content, Passphrase)).Description.Fingerprint);

        await SendAsync(browser, "DELETE", $"keys/{own.Id}", null);
        Assert.Equal(("openpgp", "noKey"), await StateAsync(browser, id));
    }

    [Fact]
    public async Task A_locked_message_goes_on_only_as_it_came()
    {
        var (me, ben) = (Make("me@example.test"), Make("ben@example.org"));
        var user = await TestUser.SignInAsync(server, await SealAsync(me, ben));
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        var file = Convert.ToBase64String(_library.Export(me.Description.Kind, me.Description.PublicData, me.Secret, "x"));
        await SendAsync(browser, "POST", "keys", $$"""{"file":"{{file}}","password":"x","passphrase":"{{Passphrase}}"}""");
        Assert.Equal(("openpgp", "opened"), await StateAsync(browser, id));
        await SendAsync(browser, "POST", $"keys/{(await browser.GetFromJsonAsync("api/v1/keys", Contract.KeyList, _token))!.Items[0].Id}/actions/lock", "{}");
        foreach (var mode in new[] { "reply", "forward" })
        {
            using var response = await browser.PostAsJsonAsync("api/v1/drafts", new(mode, id), Contract.DraftSeed, _token);
            response.EnsureSuccessStatusCode();
            var draft = (await response.Content.ReadFromJsonAsync(Contract.Draft, _token))!;
            Assert.False(draft.Encrypts);
            Assert.DoesNotContain("harbour at night", draft.Html, StringComparison.Ordinal);
            Assert.Equal(mode == "forward" ? ["message/rfc822"] : [], draft.Attachments.Select(attachment => attachment.MediaType));
        }
    }

    [Fact]
    public async Task A_signature_of_somebody_else_is_named()
    {
        var eve = Make("eve@example.org");
        var letter = MailServer.Letter("Signed");
        var user = await TestUser.SignInAsync(server, await ProtectAsync(letter, new(KeyKinds.OpenPgp, ToOwn(eve), [])));
        using var browser = user.OpenBrowser(server);
        var id = await FindIdAsync(browser);
        await SendAsync(browser, "POST", "keys", $$"""{"file":"{{Convert.ToBase64String(eve.Description.PublicData.Span)}}"}""");
        var protection = (await ReadAsync(browser, id)).Info.Protection!;
        Assert.Equal(("none", "otherAddress", "eve@example.org"), (protection.Encryption, Assert.Single(protection.Signatures).Verdict, protection.Signatures[0].Address));
    }

    [Fact]
    public async Task Keys_belong_to_one_person_and_one_session()
    {
        var user = await TestUser.SignInAsync(server, MailServer.Letter("Hello"));
        using var browser = user.OpenBrowser(server);
        using var created = await browser.PostAsJsonAsync("api/v1/keys/actions/create", new("Me", "me@example.test", Passphrase), Contract.KeyCreateRequest, _token);
        var key = Assert.Single((await created.Content.ReadFromJsonAsync(Contract.KeyList, _token))!.Items);
        Assert.Equal((true, true, true, true), (key.IsOwn, key.IsUnlocked, key.CanSign, key.CanEncrypt));
        Assert.Null((await ReadAsync(browser, await FindIdAsync(browser))).Info.Protection);

        using var other = (await TestUser.SignInAsync(server)).OpenBrowser(server);
        Assert.Empty((await other.GetFromJsonAsync("api/v1/keys", Contract.KeyList, _token))!.Items);
        await RefuseAsync(other, $"keys/{key.Id}/actions/unlock", $$"""{"passphrase":"{{Passphrase}}"}""", ProblemCodes.NotFound);

        using var signedOut = await browser.PostAsync("api/v1/session/sign-out", null, _token);
        using var again = (await user.SignInAgainAsync(server)).OpenBrowser(server);
        Assert.False(Assert.Single((await again.GetFromJsonAsync("api/v1/keys", Contract.KeyList, _token))!.Items).IsUnlocked);

        // The store never holds the secret or the passphrase as it is.
        using var refused = await again.PostAsJsonAsync("api/v1/keys/actions/create", new("Me", "me@example.test", "short"), Contract.KeyCreateRequest, _token);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    private KeyPair Make(string address) => _library.Create(address[..address.IndexOf('@', StringComparison.Ordinal)], address, DateTimeOffset.UtcNow, null);

    private static OwnKey ToOwn(KeyPair pair) => new(Guid.CreateVersion7(), pair.Description.Kind, pair.Description.PublicData, pair.Secret);

    private Task<MimeMessage> SealAsync(KeyPair recipient, KeyPair sender)
    {
        var letter = MailServer.Letter("Plans");
        letter.Body = new Multipart("mixed")
        {
            new TextPart("html") { Text = "<p>The harbour at night</p><img src=\"https://pictures.example.org/one.png\" width=\"200\" height=\"100\">" },
            new MimePart("text", "plain") { FileName = "Plan.txt", ContentDisposition = new(ContentDisposition.Attachment), Content = new MimeContent(new MemoryStream(Encoding.UTF8.GetBytes("secret plan"))) }
        };
        return ProtectAsync(letter, new(KeyKinds.OpenPgp, ToOwn(sender), [recipient.Description.PublicData]));
    }

    private async Task<MimeMessage> ProtectAsync(MimeMessage letter, SealOptions options)
    {
        using var source = new MemoryStream();
        using var target = new MemoryStream();
        await letter.WriteToAsync(source, _token);
        await server.Services.GetRequiredService<IMessageProtector>().SealAsync(source, options, target, _token);
        return await MimeMessage.LoadAsync(new MemoryStream(target.ToArray()), _token);
    }

    private async Task<Guid> FindIdAsync(HttpClient browser)
    {
        var inbox = (await browser.GetFromJsonAsync("api/v1/folders", Contract.FolderListResponse, _token))!.Items.Single(folder => folder.Role == "inbox");
        using var response = await browser.PostAsJsonAsync("api/v1/messages/query", new MessageQuery(new([inbox.Id])), Contract.MessageQuery, _token);
        return Assert.Single((await response.Content.ReadFromJsonAsync(Contract.MessageWindow, _token))!.Items).Message.Id;
    }

    private async Task<MessageBody> ReadAsync(HttpClient browser, Guid id, string query = "") => (await browser.GetFromJsonAsync($"api/v1/messages/{id}/body{query}", Contract.MessageBody, _token))!;

    private async Task<(string?, string?)> StateAsync(HttpClient browser, Guid id) => (await ReadAsync(browser, id)).Info.Protection is { } protection ? (protection.Kind, protection.Encryption) : default;

    private async Task<KeyInfo> CreateAsync(HttpClient browser, string address) => (await SendAsync(browser, "POST", "keys/actions/create", $$"""{"name":"Me","address":"{{address}}","passphrase":"{{Passphrase}}"}"""))
        .Items.Single(key => key.IsOwn && key.Addresses.Contains(address.ToLowerInvariant()));

    private async Task<KeyList> SendAsync(HttpClient browser, string method, string path, string? body)
    {
        using var request = new HttpRequestMessage(new(method), $"api/v1/{path}") { Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json") };
        using var response = await browser.SendAsync(request, _token);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(_token));
        return (await response.Content.ReadFromJsonAsync(Contract.KeyList, _token))!;
    }

    private async Task RefuseAsync(HttpClient browser, string path, string body, string code)
    {
        using var response = await browser.PostAsync($"api/v1/{path}", new StringContent(body, Encoding.UTF8, "application/json"), _token);
        await response.AssertProblemAsync(code == ProblemCodes.NotFound ? 404 : 422, code);
    }
}
