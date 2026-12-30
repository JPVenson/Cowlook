using System.Diagnostics;
using System.Text;
using Cowlook.Core.Cryptography;
using Xunit;

namespace Cowlook.Cryptography.Tests;

public sealed class MessageProtectorTests : IDisposable
{
    private const string Letter = "From: Ann <ann@example.org>\r\nTo: ben@example.org\r\nSubject: Harbour\r\nMessage-ID: <1@example.org>\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\nDie Größe des Kais. The quay is ready, and everybody who has a boat can tie it up there from Monday on.\r\n";
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly TestAuthority _authority = new();
    private readonly KeyLibrary _library;
    private readonly MessageProtector _protector;
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("cowlook-keys-");

    public MessageProtectorTests() => (_library, _protector) = (new(new(_authority), TimeProvider.System), new(new(_authority), TimeProvider.System));

    public void Dispose() => _home.Delete(recursive: true);

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task A_message_goes_out_closed_and_comes_back_open(string kind)
    {
        var (ann, ben) = (Make(kind, "ann@example.org"), Make(kind, "ben@example.org"));
        var signed = await SealAsync(new(kind, ann, []));
        Assert.Contains("Subject: Harbour", signed, StringComparison.Ordinal);
        var (opened, _) = await OpenAsync(signed, [], ann);
        var signature = Assert.Single(opened.Signatures);
        Assert.Equal((kind, EncryptionState.None, SignatureState.Valid, kind == KeyKinds.SecureMime, false), (opened.Kind, opened.Encryption, signature.State, signature.IsTrusted, opened.HasNewContent));
        Assert.Equal(["ann@example.org"], signature.Signer!.Addresses);

        var closed = await SealAsync(new(kind, ann, [ben.PublicData]));
        Assert.DoesNotContain("Kais", closed, StringComparison.Ordinal);
        var (read, text) = await OpenAsync(closed, [ben], ann);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid, true), (read.Encryption, Assert.Single(read.Signatures).State, read.HasNewContent));
        Assert.Contains("From: Ann <ann@example.org>", text, StringComparison.Ordinal);
        Assert.Contains("Kais", text, StringComparison.Ordinal);

        // Without a signature, for a locked key, and for somebody else.
        Assert.Empty((await OpenAsync(await SealAsync(new(kind, null, [ben.PublicData])), [ben], ann)).Opened.Signatures);
        var locked = (await OpenAsync(closed, [ben with { Secret = null }], ann)).Opened;
        Assert.Equal((EncryptionState.Locked, ben.Id, false), (locked.Encryption, Assert.Single(locked.KeyIds), locked.HasNewContent));
        Assert.Equal(EncryptionState.NoKey, (await OpenAsync(closed, [ann], ann)).Opened.Encryption);
    }

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task A_changed_text_is_noticed(string kind)
    {
        var ann = Make(kind, "ann@example.org");
        var signed = await SealAsync(new(kind, ann, []));
        var changed = signed.Replace("Kais", "Hais", StringComparison.Ordinal);
        Assert.NotEqual(signed, changed);
        Assert.Equal(SignatureState.Altered, Assert.Single((await OpenAsync(changed, [], ann)).Opened.Signatures).State);
    }

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task Only_the_recipients_see_the_subject(string kind)
    {
        var (ann, ben) = (Make(kind, "ann@example.org"), Make(kind, "ben@example.org"));
        var closed = await SealAsync(new(kind, ann, [ben.PublicData], HidesSubject: true));
        Assert.Contains("Subject: [...]\r\n", closed, StringComparison.Ordinal);
        Assert.DoesNotContain("Harbour", closed, StringComparison.Ordinal);
        Assert.Equal((EncryptionState.Locked, null), (await OpenAsync(closed, [ben with { Secret = null }], ann)).Opened is var locked ? (locked.Encryption, locked.Subject) : default);

        // The recipient reads an ordinary message: the real subject once, and nothing of how it was packed.
        var (opened, text) = await OpenAsync(closed, [ben], ann);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid, "Harbour"), (opened.Encryption, Assert.Single(opened.Signatures).State, opened.Subject));
        var clear = MimeKit.MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(text)), _token);
        Assert.Equal(["Harbour"], clear.Headers.Where(header => header.Id == MimeKit.HeaderId.Subject).Select(header => header.Value));
        Assert.Single(clear.From);
        Assert.DoesNotContain("HP-Outer", text, StringComparison.Ordinal);
        Assert.StartsWith("Die Größe des Kais", clear.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Programs_that_know_nothing_of_it_show_the_hidden_subject_with_the_text()
    {
        using var letter = MimeKit.MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Letter)), _token);
        letter.Subject = "Kai <3>\u00a0& Größe";
        letter.Body = new MimeKit.Multipart("mixed")
        {
            new MimeKit.MultipartAlternative { new MimeKit.TextPart("plain") { Text = "The quay\r\n\r\nis ready" }, new MimeKit.TextPart("html") { Text = "<html><body class=\"x\"><p>The quay</p></body></html>" } },
            new MimeKit.TextPart("plain") { Text = "a file", ContentDisposition = new("attachment") { FileName = "Plan.txt" } }
        };
        ProtectedHeader.Protect(letter, letter.Body, isEncrypted: true, hidesSubject: true, showsInText: true);
        Assert.Equal("[...]", letter.Subject);
        Assert.Contains("HP-Outer: Subject: [...]", letter.Body.ToString(), StringComparison.Ordinal);
        var parts = letter.BodyParts.OfType<MimeKit.TextPart>().ToArray();
        Assert.StartsWith("Subject: Kai <3>\u00a0& Größe", parts[0].Text, StringComparison.Ordinal);
        Assert.Contains("<body class=\"x\"><div class=\"header-protection-legacy-display\"><pre>Subject: Kai &lt;3&gt;", parts[1].Text, StringComparison.Ordinal);
        Assert.Equal("a file", parts[2].Text);

        // cowlook takes it out again.
        Assert.Equal("Kai <3>\u00a0& Größe", ProtectedHeader.ReadSubject(letter.Body));
        ProtectedHeader.Restore(letter, letter.Body, ProtectedHeader.ReadSubject(letter.Body));
        Assert.Equal(("The quay\r\n\r\nis ready", "<html><body class=\"x\">\r\n<p>The quay</p></body></html>"), (letter.TextBody!.ReplaceLineEndings("\r\n"), letter.HtmlBody!.ReplaceLineEndings("\r\n")));
        Assert.Equal("Kai <3>\u00a0& Größe", letter.Subject);
    }

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task A_signature_covers_the_subject(string kind)
    {
        var ann = Make(kind, "ann@example.org");
        var signed = await SealAsync(new(kind, ann, []));
        Assert.Null((await OpenAsync(signed, [], ann)).Opened.Subject);

        // Somebody has changed it on the way. The signature still holds, for the subject that was signed.
        var index = signed.IndexOf("Subject: Harbour", StringComparison.Ordinal);
        var (opened, _) = await OpenAsync($"{signed[..index]}Subject: Invoice{signed[(index + 16)..]}", [], ann);
        Assert.Equal((SignatureState.Valid, "Harbour"), (Assert.Single(opened.Signatures).State, opened.Subject));
    }

    [Fact]
    public async Task An_unknown_key_is_named()
    {
        var ann = Make(KeyKinds.OpenPgp, "ann@example.org");
        var signature = Assert.Single((await OpenAsync(await SealAsync(new(KeyKinds.OpenPgp, ann, [])), [], null)).Opened.Signatures);
        Assert.Equal((SignatureState.UnknownKey, 16), (signature.State, signature.KeyId!.Length));

        // The same inside of an encrypted message, which has to open nevertheless.
        var ben = Make(KeyKinds.OpenPgp, "ben@example.org");
        var closed = await SealAsync(new(KeyKinds.OpenPgp, ann, [ben.PublicData]));

        var (opened, text) = await OpenAsync(closed, [ben], null);
        Assert.Equal((EncryptionState.Opened, SignatureState.UnknownKey), (opened.Encryption, Assert.Single(opened.Signatures).State));
        Assert.Contains("Kais", Decode(text), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task A_key_that_was_exported_still_opens_and_signs(string kind)
    {
        var ann = Make(kind, "ann@example.org");
        var copy = ToOwn(Assert.Single(_library.ReadPairs(_library.Export(kind, ann.PublicData, ann.Secret!, "between two programs"), "between two programs")));
        var (opened, text) = await OpenAsync(await SealAsync(new(kind, copy, [ann.PublicData])), [copy], ann);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid), (opened.Encryption, Assert.Single(opened.Signatures).State));
        Assert.Contains("Kais", Decode(text), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeyKinds.OpenPgp)]
    [InlineData(KeyKinds.SecureMime)]
    public async Task Files_go_along(string kind)
    {
        var letter = MimeKit.MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(Letter)), _token);
        letter.Body = new MimeKit.Multipart("mixed")
        {
            new MimeKit.TextPart("html") { Text = "<p>The harbour at night</p><img src=\"https://pictures.example.org/one.png\" width=\"200\" height=\"100\">" },
            new MimeKit.MimePart("text", "plain") { FileName = "Plan.txt", Content = new MimeKit.MimeContent(new MemoryStream(Encoding.UTF8.GetBytes("secret plan"))) }
        };
        using var source = new MemoryStream();
        await letter.WriteToAsync(source, _token);
        using var target = new MemoryStream();
        var (ann, ben) = (Make(kind, "ann@example.org"), Make(kind, "ben@example.org"));
        await _protector.SealAsync(source, new(kind, ann, [ben.PublicData]), target, _token);

        // As a mail server hands it out: written once more by another program.
        using var delivered = new MemoryStream();
        await MimeKit.MimeMessage.Load(new MemoryStream(target.ToArray()), _token).WriteToAsync(delivered, _token);
        using var readable = new MemoryStream();
        var opened = await _protector.OpenAsync(delivered, new([ben], (_, _) => Task.FromResult<byte[]?>(null)), readable, _token);
        Assert.Equal(EncryptionState.Opened, opened.Encryption);
        var clear = MimeKit.MimeMessage.Load(new MemoryStream(readable.ToArray()), _token);
        Assert.Contains("harbour at night", clear.HtmlBody, StringComparison.Ordinal);
        Assert.Equal("Plan.txt", ((MimeKit.MimePart)clear.Attachments.Single()).FileName);
    }

    [Fact]
    public async Task An_error_of_the_store_is_no_fault_of_the_message()
    {
        var ann = Make(KeyKinds.OpenPgp, "ann@example.org");
        var message = await SealAsync(new(KeyKinds.OpenPgp, ann, []));
        var ring = new KeyRing([], (_, _) => throw new InvalidOperationException("The store is gone."));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _protector.OpenAsync(new MemoryStream(Encoding.UTF8.GetBytes(message)), ring, new MemoryStream(), _token));
    }

    [Fact]
    public async Task A_certificate_nobody_vouches_for_is_valid_but_not_trusted()
    {
        var stranger = Assert.Single(_library.ReadPairs(new TestAuthority().Issue("Ann", "ann@example.org"), TestAuthority.Password));
        var signature = Assert.Single((await OpenAsync(await SealAsync(new(KeyKinds.SecureMime, ToOwn(stranger), [])), [], null)).Opened.Signatures);
        Assert.Equal((SignatureState.Valid, false), (signature.State, signature.IsTrusted));
    }

    [Fact]
    public async Task Keys_that_have_ended_are_refused()
    {
        var old = ToOwn(_library.Create("Ann", "ann@example.org", Now.AddYears(-2), Now.AddYears(-1)));
        await Assert.ThrowsAsync<KeyException>(() => SealAsync(new(KeyKinds.OpenPgp, old, [])));
        await Assert.ThrowsAsync<KeyException>(() => SealAsync(new(KeyKinds.OpenPgp, null, [old.PublicData])));
        var certificate = ToOwn(Assert.Single(_library.ReadPairs(_authority.Issue("Ann", "ann@example.org", Now.AddDays(-9), Now.AddDays(-2)), TestAuthority.Password)));
        await Assert.ThrowsAsync<KeyException>(() => SealAsync(new(KeyKinds.SecureMime, certificate, [])));
    }

    [Fact]
    public async Task Ordinary_mail_is_left_alone()
    {
        foreach (var message in new[] { Letter, "", "no message", Letter.Replace("text/plain", "text/html", StringComparison.Ordinal),
            "Content-Type: multipart/encrypted; boundary=x\r\n\r\n--x\r\n\r\nnothing\r\n--x--", "Content-Type: application/pkcs7-mime\r\n\r\nnothing" })
        {
            var (opened, readable) = await OpenAsync(message, [], null);
            Assert.Equal((false, ""), (opened.HasNewContent, readable));
        }
    }

    [Fact]
    public async Task A_part_beside_readable_text_stays_closed()
    {
        // The readable text could send the secret one away with it, for example inside the address of a picture.
        var ben = Make(KeyKinds.OpenPgp, "ben@example.org");
        var closed = await SealAsync(new(KeyKinds.OpenPgp, null, [ben.PublicData]));
        var inner = closed[closed.IndexOf("Content-Type:", StringComparison.Ordinal)..];
        var mixed = $"From: eve@example.org\r\nContent-Type: multipart/mixed; boundary=around\r\n\r\n--around\r\nContent-Type: text/html\r\n\r\n<img src=\"https://example.org/\r\n--around\r\n{inner}\r\n--around--\r\n";
        Assert.Equal((null, false), ((await OpenAsync(mixed, [ben], null)).Opened.Kind, (await OpenAsync(mixed, [ben], null)).Opened.HasNewContent));
    }

    [Fact]
    public async Task Gpg_and_cowlook_understand_each_other()
    {
        Assert.SkipUnless(await ExistsAsync("gpg"), "gpg is not installed.");
        await File.WriteAllTextAsync(PathOf("letter"), "Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\nDie Größe des Kais.\r\n", _token);

        // A key of gpg is read here, and one from here is read by gpg.
        await GpgAsync("--batch", "--passphrase", "", "--quick-generate-key", "Ben Carter <ben@example.org>", "default", "default", "1y");
        await GpgAsync("--batch", "--passphrase", "secret Größe", "--quick-generate-key", "Clara <clara@example.org>", "rsa2048", "default", "never");
        await GpgAsync("--batch", "--pinentry-mode", "loopback", "--passphrase", "", "--output", PathOf("ben.asc"), "--armor", "--export-secret-keys", "ben@example.org");
        var ben = ToOwn(Assert.Single(_library.ReadPairs(await File.ReadAllBytesAsync(PathOf("ben.asc"), _token), "")));
        await GpgAsync("--batch", "--pinentry-mode", "loopback", "--passphrase", "secret Größe", "--output", PathOf("clara.asc"), "--armor", "--export-secret-keys", "clara@example.org");
        var clara = await File.ReadAllBytesAsync(PathOf("clara.asc"), _token);
        Assert.Equal(KeyProblem.WrongPassword, Assert.Throws<KeyException>(() => _library.ReadPairs(clara, "wrong")).Problem);
        Assert.Equal("RSA 2048", Assert.Single(_library.ReadPairs(clara, "secret Größe")).Description.Algorithm);
        var ann = _library.Create("Ann Größe", "ann@example.org", Now, null);
        await File.WriteAllBytesAsync(PathOf("ann.asc"), _library.Export(KeyKinds.OpenPgp, ann.Description.PublicData, ann.Secret, "from cowlook"), _token);
        await GpgAsync("--batch", "--pinentry-mode", "loopback", "--passphrase", "from cowlook", "--import", PathOf("ann.asc"));
        await GpgAsync("--batch", "--pinentry-mode", "loopback", "--passphrase", "from cowlook", "--local-user", "ann@example.org", "--armor", "--detach-sign", "--output", PathOf("proof"), PathOf("letter"));

        // From gpg: signed and encrypted, detached and clear.
        await GpgAsync("--batch", "--trust-model", "always", "--local-user", "ben@example.org", "--recipient", "ann@example.org", "--armor", "--sign", "--encrypt", "--output", PathOf("closed"), PathOf("letter"));
        var closed = "From: ben@example.org\r\nContent-Type: multipart/encrypted; protocol=\"application/pgp-encrypted\"; boundary=x\r\n\r\n--x\r\nContent-Type: application/pgp-encrypted\r\n\r\nVersion: 1\r\n\r\n--x\r\nContent-Type: application/octet-stream\r\n\r\n"
            + await File.ReadAllTextAsync(PathOf("closed"), _token) + "\r\n--x--\r\n";
        var (opened, text) = await OpenAsync(closed, [ToOwn(ann)], ben);
        Assert.Equal((EncryptionState.Opened, SignatureState.Valid), (opened.Encryption, Assert.Single(opened.Signatures).State));
        Assert.Contains("Kais", text, StringComparison.Ordinal);

        await File.WriteAllTextAsync(PathOf("plain"), "The quay is ready.\n", _token);
        await GpgAsync("--batch", "--local-user", "ben@example.org", "--clearsign", "--output", PathOf("clear"), PathOf("plain"));
        var clear = "From: ben@example.org\r\nContent-Type: text/plain\r\n\r\n" + await File.ReadAllTextAsync(PathOf("clear"), _token);
        (opened, text) = await OpenAsync(clear, [], ben);
        Assert.Equal((SignatureState.Valid, true), (Assert.Single(opened.Signatures).State, opened.HasNewContent));
        Assert.Contains("quay is ready", Decode(text), StringComparison.Ordinal);
        Assert.False((await OpenAsync(clear + "\r\nPay today!\r\n", [], ben)).Opened.HasNewContent);

        // To gpg.
        var ours = await SealAsync(new(KeyKinds.OpenPgp, ToOwn(ann), [ben.PublicData]));
        await File.WriteAllTextAsync(PathOf("ours"), ours[ours.IndexOf("-----BEGIN PGP MESSAGE", StringComparison.Ordinal)..], _token);
        var result = await GpgAsync("--batch", "--trust-model", "always", "--decrypt", PathOf("ours"));
        Assert.Contains("Kais", Decode(result.Output), StringComparison.Ordinal);
        Assert.Contains("Good signature from \"Ann Größe <ann@example.org>\"", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Openssl_and_cowlook_understand_each_other()
    {
        Assert.SkipUnless(await ExistsAsync("openssl"), "openssl is not installed.");
        var pair = Assert.Single(_library.ReadPairs(_authority.Issue("Ann", "ann@example.org"), TestAuthority.Password));
        var ann = ToOwn(pair);
        await File.WriteAllBytesAsync(PathOf("ann.p12"), _library.Export(KeyKinds.SecureMime, ann.PublicData, pair.Secret, "for openssl"), _token);
        await RunAsync("openssl", "pkcs12", "-in", PathOf("ann.p12"), "-passin", "pass:for openssl", "-nodes", "-out", PathOf("ann.pem"));
        await File.WriteAllTextAsync(PathOf("letter"), "Content-Type: text/plain; charset=utf-8\r\n\r\nThe quay is ready.\r\n", _token);

        // Opaque: the text lies inside of the signature.
        await RunAsync("openssl", "cms", "-sign", "-nodetach", "-signer", PathOf("ann.pem"), "-in", PathOf("letter"), "-out", PathOf("opaque"), "-from", "ann@example.org");
        var (opened, text) = await OpenAsync(await File.ReadAllTextAsync(PathOf("opaque"), _token), [], null);
        Assert.Equal((SignatureState.Valid, true, true), (Assert.Single(opened.Signatures).State, opened.Signatures[0].IsTrusted, opened.HasNewContent));
        Assert.Contains("quay is ready", text, StringComparison.Ordinal);

        await RunAsync("openssl", "cms", "-encrypt", "-aes256", "-in", PathOf("letter"), "-out", PathOf("closed"), "-from", "ben@example.org", PathOf("ann.pem"));
        (opened, text) = await OpenAsync(await File.ReadAllTextAsync(PathOf("closed"), _token), [ann], null);
        Assert.Equal((EncryptionState.Opened, 0), (opened.Encryption, opened.Signatures.Count));
        Assert.Contains("quay is ready", text, StringComparison.Ordinal);

        await File.WriteAllTextAsync(PathOf("ours"), await SealAsync(new(KeyKinds.SecureMime, ann, [ann.PublicData])), _token);
        await RunAsync("openssl", "cms", "-decrypt", "-in", PathOf("ours"), "-recip", PathOf("ann.pem"), "-out", PathOf("signed"));
        Assert.Contains("Kais", Decode((await RunAsync("openssl", "cms", "-verify", "-noverify", "-in", PathOf("signed"))).Output), StringComparison.Ordinal);
    }

    private OwnKey Make(string kind, string address) => ToOwn(kind == KeyKinds.OpenPgp ? _library.Create(address[..3], address, Now, null)
        : Assert.Single(_library.ReadPairs(_authority.Issue(address[..3], address), TestAuthority.Password)));

    private static OwnKey ToOwn(KeyPair pair) => new(Guid.CreateVersion7(), pair.Description.Kind, pair.Description.PublicData, pair.Secret);

    private async Task<string> SealAsync(SealOptions options)
    {
        using var target = new MemoryStream();
        await _protector.SealAsync(new MemoryStream(Encoding.UTF8.GetBytes(Letter)), options, target, _token);
        return Encoding.UTF8.GetString(target.ToArray());
    }

    private async Task<(OpenedMessage Opened, string Readable)> OpenAsync(string message, IReadOnlyList<OwnKey> own, OwnKey? sender)
    {
        using var readable = new MemoryStream();
        var opened = await _protector.OpenAsync(new MemoryStream(Encoding.UTF8.GetBytes(message)), new(own, (_, _) => Task.FromResult(sender?.PublicData.ToArray())), readable, _token);
        return (opened, Encoding.UTF8.GetString(readable.ToArray()));
    }

    /// <summary>The text of a message or of one part, whatever way it was encoded for the transport.</summary>
    private static string Decode(string message)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(message));
        var body = MimeKit.MimeEntity.Load(stream);
        return body is MimeKit.TextPart text ? text.Text : message;
    }

    private string PathOf(string name) => Path.Combine(_home.FullName, name);

    private Task<(string Output, string Error)> GpgAsync(params string[] arguments) => RunAsync("gpg", ["--homedir", _home.FullName, "--display-charset", "utf-8", .. arguments]);

    private static async Task<bool> ExistsAsync(string program)
    {
        try
        {
            await RunAsync(program, program == "gpg" ? "--version" : "version");
            return true;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static async Task<(string Output, string Error)> RunAsync(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', arguments)}: {await error}");
        return (await output, await error);
    }
}
