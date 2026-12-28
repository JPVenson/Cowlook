using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;
using Cowlook.Providers.Sieve.Protocol;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Smtp;
using Microsoft.Extensions.Logging.Abstractions;
using MimeKit;
using Xunit;

[assembly: SuppressMessage("Reliability", "CA2007", Justification = "xUnit has no synchronisation context to avoid.")]

namespace Cowlook.Providers.Sieve.Integration.Tests;

/// <summary>
/// A mail server with one mailbox whose filters the tests change. The scripts found there are put back at the end, and every
/// message of a test is removed again.
/// </summary>
public abstract class MailServer : IAsyncLifetime
{
    private readonly List<string> _subjects = [];
    private readonly HashSet<string> _mailboxes = [];
    private readonly Dictionary<string, byte[]> _found = [];
    private string? _foundActive;
    private string? _unavailable;

    public abstract string User { get; }

    public abstract string Password { get; }

    internal abstract FilterAccount Account { get; }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        try
        {
            using var probe = new TcpClient();
            await probe.ConnectAsync(Account.Endpoint.Host, Account.Endpoint.Port).WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception exception) when (exception is SocketException or TimeoutException)
        {
            _unavailable = $"{Account.Endpoint.Host}:{Account.Endpoint.Port} is not reachable, the test server is not running.";
            return;
        }

        _mailboxes.Add(User);
        await using var client = await LogInAsync();
        foreach (var script in await client.ListScriptsAsync(CancellationToken.None))
        {
            _found[script.Name] = (await client.GetScriptAsync(script.Name, CancellationToken.None)).ToArray();
            _foundActive = script.IsActive ? script.Name : _foundActive;
        }

        await RemoveScriptsAsync(client);
    }

    /// <summary>Starts a test: skipped without a server, otherwise with a mailbox without scripts.</summary>
    internal async Task PrepareAsync()
    {
        Assert.SkipWhen(_unavailable is not null, _unavailable ?? "");
        await using var client = await LogInAsync();
        await RemoveScriptsAsync(client);
        await client.LogoutAsync();
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (_unavailable is not null)
        {
            return;
        }

        await using (var client = await LogInAsync())
        {
            await RemoveScriptsAsync(client);
            foreach (var (name, content) in _found)
            {
                await client.PutScriptAsync(name, content, CancellationToken.None);
            }

            await client.SetActiveAsync(_foundActive ?? "", CancellationToken.None);
            await client.LogoutAsync();
        }

        foreach (var address in _mailboxes)
        {
            await using var mailbox = await Mailbox.OpenAsync(this, address);
            foreach (var subject in _subjects)
            {
                await mailbox.PurgeAsync(subject);
            }
        }
    }

    internal async Task<ManageSieveClient> LogInAsync()
    {
        var client = await ManageSieveClient.ConnectAsync(Account, ManageSieveLimits.Default, TimeProvider.System, CancellationToken.None);
        await client.AuthenticateAsync(new FilterCredential(User, Password), CancellationToken.None);
        return client;
    }

    internal async Task<Mailbox> OpenMailboxAsync(string? address = null)
    {
        _mailboxes.Add(address ?? User);
        return await Mailbox.OpenAsync(this, address ?? User);
    }

    internal SieveFilterProvider CreateProvider() => (SieveFilterProvider)
        new SieveFilterProviderFactory(TimeProvider.System, NullLogger<SieveFilterProvider>.Instance).Create(Account).Rules;

    /// <summary>A text nobody else uses. Messages with it in the subject are removed at the end.</summary>
    internal string NewSubject()
    {
        var subject = "cl" + Guid.NewGuid().ToString("N")[..12];
        Remember(subject);
        return subject;
    }

    /// <summary>Has messages with this text in the subject removed at the end as well.</summary>
    internal void Remember(string subject) => _subjects.Add(subject);

    /// <summary>Sends a message through the submission service, by default to the mailbox under test.</summary>
    internal async Task SendAsync(string from, string subject, Action<MimeMessage>? change = null, string? recipient = null, string? envelopeSender = null)
    {
        var message = new MimeMessage { Subject = subject, Body = new TextPart("plain") { Text = "Hello" } };
        message.From.Add(new MailboxAddress("Test", from));
        message.To.Add(new MailboxAddress(null, recipient ?? User));
        change?.Invoke(message);
        using var client = new SmtpClient();
        await ConnectSmtpAsync(client);
        await client.AuthenticateAsync(from, Password, Token);
        await client.SendAsync(
            new SendRequest(message, new MailboxAddress(null, envelopeSender ?? from), [new MailboxAddress(null, recipient ?? User)]), Token);
        await client.DisconnectAsync(quit: true, Token);
    }

    internal abstract Task ConnectImapAsync(ImapClient client);

    internal abstract Task ConnectSmtpAsync(SmtpClient client);

    private static async Task RemoveScriptsAsync(ManageSieveClient client)
    {
        await client.SetActiveAsync("", CancellationToken.None);
        foreach (var script in await client.ListScriptsAsync(CancellationToken.None))
        {
            await client.DeleteScriptAsync(script.Name, CancellationToken.None);
        }
    }
}
