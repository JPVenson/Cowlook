using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Cowlook.Core.Mail;
using Cowlook.Core.Configuration;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using Xunit;

namespace Cowlook.Providers.Sieve.Tests;

public sealed class ManageSieveClientTests
{
    private static readonly ManageSieveLimits Limits = new()
    {
        Connect = TimeSpan.FromSeconds(5),
        Command = TimeSpan.FromSeconds(5),
        Logout = TimeSpan.FromMilliseconds(300),
        MaxLiteralBytes = 100_000,
        MaxLineBytes = 5_000,
        MaxResponseBytes = 150_000
    };

    [Fact]
    public async Task Every_command_is_spelled_as_the_standard_says()
    {
        await using var server = new FakeServer(async server =>
        {
            await server.LogInAsync();
            await server.AnswerAsync("\"summer \\\"24\\\"\"\r\n{7}\r\ncowlook ACTIVE\r\n\"größe\"\r\nOK \"done\"\r\n");
            await server.AnswerAsync("{16}\r\nkeep;\r\nOK \"x\"\r\n\0\r\nOK\r\n");
            await server.AnswerAsync("OK\r\n");
            await server.AnswerAsync("NO (QUOTA/MAXSIZE) \"too big\"\r\n");
            await server.AnswerAsync("OK (WARNINGS) {9}\r\nline 1: x\r\n");
            await server.AnswerAsync("NO \"line 2: error\"\r\n");
            await server.AnswerAsync("OK\r\n");
            await server.AnswerAsync("OK\r\n");
            await server.AnswerAsync("OK\r\n");
            await server.AnswerAsync("OK\r\n");
            await server.AnswerAsync("OK \"bye\"\r\n");
        });
        await using var client = await LogInAsync(server);
        Assert.Equal((100, true), (client.Capabilities.MaxRedirects, client.Capabilities.SupportsCheckScript));
        Assert.Equal(["body", "fileinto"], client.Capabilities.Extensions.Order());

        var token = TestContext.Current.CancellationToken;
        Assert.Equal([new("summer \"24\"", false), new("cowlook", true), new("größe", false)], await client.ListScriptsAsync(token));
        Assert.Equal("keep;\r\nOK \"x\"\r\n\0", Encoding.UTF8.GetString((await client.GetScriptAsync("a \"b\" \\ ä", token)).Span));
        Assert.True(await client.HaveSpaceAsync("cowlook", 12, token));
        Assert.False(await client.HaveSpaceAsync("cowlook", 99999, token));
        Assert.Equal(new SieveCheckResult(true, "line 1: x"), await client.CheckScriptAsync("keep;\r\nLOGOUT\r\n"u8.ToArray(), token));
        Assert.Equal(new SieveCheckResult(false, "line 2: error"), await client.PutScriptAsync("cowlook", "x"u8.ToArray(), token));
        await client.SetActiveAsync("line\r\nLOGOUT", token);
        await client.SetActiveAsync("", token);
        await client.RenameScriptAsync("old", new string('n', 1100), token);
        await client.DeleteScriptAsync("old", token);
        await client.LogoutAsync();

        Assert.Equal(
        [
            $"AUTHENTICATE \"PLAIN\" \"{Convert.ToBase64String("\0anna@example.org\0päss"u8)}\"\r\n",
            "CAPABILITY\r\n",
            "LISTSCRIPTS\r\n",
            "GETSCRIPT \"a \\\"b\\\" \\\\ ä\"\r\n",
            "HAVESPACE \"cowlook\" 12\r\n",
            "HAVESPACE \"cowlook\" 99999\r\n",
            "CHECKSCRIPT {15+}\r\nkeep;\r\nLOGOUT\r\n\r\n",
            "PUTSCRIPT \"cowlook\" {1+}\r\nx\r\n",
            "SETACTIVE {12+}\r\nline\r\nLOGOUT\r\n",
            "SETACTIVE \"\"\r\n",
            $"RENAMESCRIPT \"old\" {{1100+}}\r\n{new string('n', 1100)}\r\n",
            "DELETESCRIPT \"old\"\r\n",
            "LOGOUT\r\n"
        ], server.Commands);
    }

    [Theory]
    [InlineData("NO (NONEXISTENT) \"no such script\"", ManageSieveError.NonExistent)]
    [InlineData("NO (ALREADYEXISTS)", ManageSieveError.AlreadyExists)]
    [InlineData("NO (ACTIVE) \"in use\"", ManageSieveError.Active)]
    [InlineData("no (quota/maxscripts) \"full\"", ManageSieveError.Quota)]
    [InlineData("NO (QUOTA) {4}\r\nfull", ManageSieveError.Quota)]
    [InlineData("NO (TRYLATER) \"busy\"", ManageSieveError.Unavailable)]
    [InlineData("NO (TAG {3}\r\na\"b \"c\") \"odd\"", ManageSieveError.Refused)]
    [InlineData("NO", ManageSieveError.Refused)]
    [InlineData("BYE \"shutting down\"", ManageSieveError.Unavailable)]
    [InlineData("BYE (REFERRAL \"sieve://other.example\") \"go there\"", ManageSieveError.Unavailable)]
    [InlineData("BYE (TRYLATER)", ManageSieveError.Unavailable)]
    internal async Task A_refusal_has_a_meaning(string answer, ManageSieveError expected)
    {
        await using var server = new FakeServer(async server =>
        {
            await server.LogInAsync();
            await server.AnswerAsync(answer + "\r\n");
            await server.SleepAsync();
        });
        await using var client = await LogInAsync(server);
        var exception = await Assert.ThrowsAsync<ManageSieveException>(() => client.DeleteScriptAsync("x", TestContext.Current.CancellationToken));
        Assert.Equal(expected, exception.Error);
        Assert.DoesNotContain("other.example", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("HELLO\r\n")]
    [InlineData("OK \"unterminated\r\n")]
    [InlineData("OK \"text\" more\r\n")]
    [InlineData("OK\n")]
    [InlineData("OK (WARNINGS\r\n")]
    [InlineData("{5}\r\nab")]
    [InlineData("{}\r\n")]
    [InlineData("{-1}\r\n")]
    [InlineData("{5\r\nabcde\r\n")]
    [InlineData("{100001}\r\n")]
    [InlineData("{99999999999}\r\n")]
    [InlineData("{999999999999999999999999}\r\n")]
    [InlineData("\0\0\0\0\r\n")]
    [InlineData("HTTP/1.1 400 Bad Request\r\n\r\n")]
    [InlineData("OK \"a\" ACTIVE\r\n")]
    [InlineData("\"a\"b\r\nOK\r\n")]
    [InlineData("OK\r\n")]
    [InlineData("\"a\"\r\n\"b\"\r\nOK\r\n")]
    public async Task A_broken_answer_is_an_error_and_ends_the_connection(string answer)
    {
        await using var server = new FakeServer(async server =>
        {
            await server.LogInAsync();
            await server.AnswerAsync(answer);
        });
        await using var client = await LogInAsync(server);
        var token = TestContext.Current.CancellationToken;
        var exception = await Assert.ThrowsAsync<ManageSieveException>(() => client.GetScriptAsync("x", token));
        Assert.True(exception.Error is ManageSieveError.Protocol or ManageSieveError.Unavailable);
        Assert.Equal(ManageSieveError.Unavailable, (await Assert.ThrowsAsync<ManageSieveException>(() => client.ListScriptsAsync(token))).Error);
        Assert.Equal(3, server.Commands.Count);
    }

    [Fact]
    public async Task Endless_answers_are_cut_off()
    {
        foreach (var piece in new[] { new string('x', 1000), "\"a\"\r\n", "{50000}\r\n" + new string('x', 50_000) + "\r\n", "\"" + new string('x', 1000) + "\" " })
        {
            await using var server = new FakeServer(async server =>
            {
                await server.LogInAsync();
                await server.ReceiveAsync();
                for (var count = 0; count < 100_000; count++)
                {
                    await server.SendAsync(piece);
                }
            });
            await using var client = await LogInAsync(server);
            var exception = await Assert.ThrowsAsync<ManageSieveException>(() => client.ListScriptsAsync(TestContext.Current.CancellationToken));
            Assert.Equal(ManageSieveError.Protocol, exception.Error);
        }
    }

    [Fact]
    public async Task Random_answers_never_cause_anything_but_the_one_exception()
    {
        var random = new Random(303);
        for (var run = 0; run < 150; run++)
        {
            var answer = Encoding.UTF8.GetBytes("{12}\r\nkeep;\r\nstop;\r\n\"name\" ACTIVE\r\nNO (QUOTA/MAXSIZE {2}\r\nab) \"te\\\"xt\"\r\nOK\r\n");
            for (var change = random.Next(1, 6); change > 0; change--)
            {
                answer[random.Next(answer.Length)] = random.Next(3) == 0 ? (byte)random.Next(256) : "\"{}()\r\n\\ 09+OK"u8[random.Next(14)];
            }

            await using var server = new FakeServer(async server =>
            {
                await server.LogInAsync();
                await server.ReceiveAsync();
                await server.SendAsync(answer[..random.Next(answer.Length)]);
            });
            await using var client = await LogInAsync(server);
            try
            {
                await client.ListScriptsAsync(TestContext.Current.CancellationToken);
            }
            catch (ManageSieveException)
            {
                // Expected for nearly all of them.
            }
        }
    }

    [Fact]
    public async Task A_silent_server_costs_no_more_than_the_time_limit()
    {
        await using var server = new FakeServer(async server =>
        {
            await server.LogInAsync();
            await server.ReceiveAsync();
            await server.SendAsync("{100}\r\nhalf");
            await server.SleepAsync();
        });
        await using var client = await LogInAsync(server, Limits with { Command = TimeSpan.FromMilliseconds(300) });
        var exception = await Assert.ThrowsAsync<ManageSieveException>(() => client.GetScriptAsync("x", TestContext.Current.CancellationToken));
        Assert.Equal(ManageSieveError.Unavailable, exception.Error);
        await client.LogoutAsync();
        Assert.Equal(3, server.Commands.Count);

        await using var mute = new FakeServer(server => server.SleepAsync());
        exception = await Assert.ThrowsAsync<ManageSieveException>(() => LogInAsync(mute, Limits with { Connect = TimeSpan.FromMilliseconds(300) }));
        Assert.Equal(ManageSieveError.Unavailable, exception.Error);
    }

    [Fact]
    public async Task The_caller_can_give_up()
    {
        await using var server = new FakeServer(async server =>
        {
            await server.LogInAsync();
            await server.SleepAsync();
        });
        await using var client = await LogInAsync(server);
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ListScriptsAsync(stop.Token));
    }

    [Fact]
    public async Task A_server_that_is_not_there_is_unavailable()
    {
        var server = new FakeServer(server => server.SleepAsync());
        var account = server.Account;
        await server.DisposeAsync();
        var exception = await Assert.ThrowsAsync<ManageSieveException>(
            () => ManageSieveClient.ConnectAsync(account, Limits, TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.Equal(ManageSieveError.Unavailable, exception.Error);
    }

    [Theory]
    [InlineData("NO \"wrong password\"", ManageSieveError.AuthenticationFailed)]
    [InlineData("NO (AUTH-TOO-WEAK) \"no\"", ManageSieveError.AuthenticationFailed)]
    [InlineData("NO (TRYLATER) \"temporary failure\"", ManageSieveError.Unavailable)]
    [InlineData("\"challenge\"", ManageSieveError.Unavailable)]
    internal async Task A_refused_login_is_told_apart_from_a_broken_server(string answer, ManageSieveError expected)
    {
        await using var server = new FakeServer(async server =>
        {
            await server.SendAsync(FakeServer.PlainGreeting);
            await server.AnswerAsync(answer + "\r\n");
        });
        var exception = await Assert.ThrowsAsync<ManageSieveException>(() => LogInAsync(server));
        Assert.Equal(expected, exception.Error);
        Assert.DoesNotContain("päss", exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_never_travels_unprotected()
    {
        // No STARTTLS offered, STARTTLS refused, and an answer with data an attacker added.
        foreach (var (greeting, answer) in new[]
        {
            (FakeServer.PlainGreeting, null),
            (FakeServer.TlsGreeting, "NO \"not today\"\r\n"),
            (FakeServer.TlsGreeting, "OK\r\n\"SASL\" \"PLAIN\"\r\nOK\r\n")
        })
        {
            await using var server = new FakeServer(async server =>
            {
                await server.SendAsync(greeting);
                if (answer is not null)
                {
                    await server.AnswerAsync(answer);
                }

                await server.ReceiveAsync();
            });
            var exception = await Assert.ThrowsAsync<ManageSieveException>(() => LogInAsync(server, security: FilterTransportSecurity.StartTls));
            Assert.Equal(ManageSieveError.Insecure, exception.Error);
            Assert.DoesNotContain(server.Commands, command => command.StartsWith("AUTHENTICATE", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task The_certificate_has_to_carry_the_name_and_lead_to_a_known_root()
    {
        using var root = CreateRoot("CN=Test root");
        using var otherRoot = CreateRoot("CN=Other root");
        using var good = CreateLeaf(root, "localhost", expired: false);
        using var wrongName = CreateLeaf(root, "mail.example.org", expired: false);
        using var expired = CreateLeaf(root, "localhost", expired: true);
        var anchor = Path.Combine(AppContext.BaseDirectory, $"root-{Guid.NewGuid():N}.pem");
        await File.WriteAllTextAsync(anchor, root.ExportCertificatePem(), TestContext.Current.CancellationToken);
        var otherAnchor = Path.Combine(AppContext.BaseDirectory, $"root-{Guid.NewGuid():N}.pem");
        await File.WriteAllTextAsync(otherAnchor, otherRoot.ExportCertificatePem(), TestContext.Current.CancellationToken);
        try
        {
            await using (var server = SecuredServer(good))
            {
                await using var client = await LogInAsync(server, security: FilterTransportSecurity.StartTls, host: "localhost", anchor: anchor);
                Assert.Equal(["fileinto"], client.Capabilities.Extensions);
                Assert.Equal(["STARTTLS\r\n", "CAPABILITY\r\n"], server.Commands.Where(command => !command.StartsWith("AUTH", StringComparison.Ordinal)));
            }

            foreach (var (certificate, file) in new[] { (good, null), (good, otherAnchor), (wrongName, anchor), (expired, anchor), (good, "/nonexistent.pem") })
            {
                await using var server = SecuredServer(certificate);
                var exception = await Assert.ThrowsAsync<ManageSieveException>(
                    () => LogInAsync(server, security: FilterTransportSecurity.StartTls, host: "localhost", anchor: file));
                Assert.Equal(ManageSieveError.Insecure, exception.Error);
                Assert.DoesNotContain(server.Commands, command => command.StartsWith("AUTHENTICATE", StringComparison.Ordinal));
            }

            // In a Docker network the server has the name of its container, and its certificate still that of the mail server. One for the host itself is as good.
            foreach (var (certificate, name, isAccepted) in new[] { (wrongName, "mail.example.org", true), (good, "mail.example.org", true), (wrongName, "other.example.org", false) })
            {
                await using var server = SecuredServer(certificate);
                var logIn = () => LogInAsync(server, security: FilterTransportSecurity.StartTls, host: "localhost", anchor: anchor, serverName: name);
                if (isAccepted)
                {
                    await (await logIn()).DisposeAsync();
                }
                else
                {
                    Assert.Equal(ManageSieveError.Insecure, (await Assert.ThrowsAsync<ManageSieveException>(logIn)).Error);
                }

                // The check of the connections says the same, and never comes as far as the password.
                await using var again = SecuredServer(certificate);
                var backEnd = new BackEndOptions("mailcow", "mailcow", "mailcow", name, new($"https://{name}/"), null, anchor, new("", new("", ""), new("", ""), "label"), new(new(name, 993), 400), new(name, 465), new(true, false, false), new(null));
                var probe = Assert.Single(await new SieveProbe(backEnd, new("localhost", again.Account.Endpoint.Port), label: "").ProbeAsync(TestContext.Current.CancellationToken));
                Assert.Equal(("sieve", isAccepted ? ProbeFailure.None : ProbeFailure.Certificate), (probe.Service, probe.Failure));
                Assert.DoesNotContain(again.Commands, command => command.StartsWith("AUTHENTICATE", StringComparison.Ordinal));
            }
        }
        finally
        {
            File.Delete(anchor);
            File.Delete(otherAnchor);
        }
    }

    private static FakeServer SecuredServer(X509Certificate2 certificate) => new(async server =>
    {
        await server.SendAsync(FakeServer.TlsGreeting);
        await server.AnswerAsync("OK\r\n");
        await server.SecureAsync(certificate);
        await server.SendAsync("\"SIEVE\" \"fileinto\"\r\n\"SASL\" \"PLAIN\"\r\nOK\r\n");
        await server.AnswerAsync("OK\r\n");
        await server.AnswerAsync("\"SIEVE\" \"fileinto\"\r\nOK\r\n");
        await server.SleepAsync();
    });

    private static async Task<ManageSieveClient> LogInAsync(
        FakeServer server,
        ManageSieveLimits? limits = null,
        FilterTransportSecurity security = FilterTransportSecurity.NoneForDevelopment,
        string? host = null,
        string? anchor = null,
        string? serverName = null)
    {
        var account = server.Account with { Security = security, TrustAnchorFile = anchor };
        account = account with { Endpoint = new EndpointOptions(host ?? account.Endpoint.Host, account.Endpoint.Port) { ServerName = serverName } };
        var token = TestContext.Current.CancellationToken;
        var client = await ManageSieveClient.ConnectAsync(account, limits ?? Limits, TimeProvider.System, token);
        try
        {
            await client.AuthenticateAsync(await account.GetCredentialAsync(token), token);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    private static X509Certificate2 CreateRoot(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 CreateLeaf(X509Certificate2 root, string host, bool expired)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=" + host, key, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var end = DateTimeOffset.UtcNow.AddDays(expired ? -1 : 10);
        using var certificate = request.Create(root, DateTimeOffset.UtcNow.AddDays(-20), end, RandomNumberGenerator.GetBytes(8));
        return certificate.CopyWithPrivateKey(key);
    }
}
