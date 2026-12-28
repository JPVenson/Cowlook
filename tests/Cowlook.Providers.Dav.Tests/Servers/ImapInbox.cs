using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace Cowlook.Providers.Dav.Tests.Servers;

/// <summary>Reads and removes the messages of a test in one inbox. Just enough IMAP for that.</summary>
internal sealed partial class ImapInbox : IAsyncDisposable
{
    private readonly TcpClient _socket = new();
    private SslStream _stream = null!;
    private int _tag;

    public static async Task<ImapInbox> OpenAsync(string address, string password)
    {
        var inbox = new ImapInbox();
        await inbox._socket.ConnectAsync("mail.rig.test", 993, TestContext.Current.CancellationToken);
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.AddRange(TestServer.LoadRigAuthority());
        inbox._stream = new(inbox._socket.GetStream());
        await inbox._stream.AuthenticateAsClientAsync(new() { TargetHost = "mail.rig.test", CertificateChainPolicy = policy }, TestContext.Current.CancellationToken);
        await inbox.SendAsync($"LOGIN {address} {password}");
        await inbox.SendAsync("SELECT INBOX");
        return inbox;
    }

    /// <summary>The scheduling methods of all messages that contain a text, in the order of their arrival.</summary>
    public async Task<List<string>> FindMethodsAsync(string text)
    {
        var methods = new List<string>();
        foreach (var uid in await FindAsync(text))
        {
            methods.Add(Method().Match(await SendAsync($"UID FETCH {uid} BODY.PEEK[]")).Groups[1].Value.ToUpperInvariant());
        }

        return methods;
    }

    public async Task RemoveAsync(string text)
    {
        foreach (var uid in await FindAsync(text))
        {
            await SendAsync($"UID STORE {uid} +FLAGS.SILENT (\\Deleted)");
            await SendAsync($"UID EXPUNGE {uid}");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stream.DisposeAsync();
        _socket.Dispose();
    }

    private async Task<string[]> FindAsync(string text)
    {
        await SendAsync("NOOP");
        return SearchResult().Match(await SendAsync($"UID SEARCH TEXT \"{text}\"")).Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    private async Task<string> SendAsync(string command)
    {
        var tag = $"t{++_tag}";
        await _stream.WriteAsync(Encoding.ASCII.GetBytes($"{tag} {command}\r\n"));
        var answer = new StringBuilder();
        var buffer = new byte[8192];
        while (Regex.Match(answer.ToString(), $@"(?:^|\n){tag} (OK|NO|BAD)[^\n]*\n") is var end)
        {
            if (end.Success)
            {
                return end.Groups[1].Value == "OK" ? answer.ToString() : throw new IOException($"IMAP: {end.Value.Trim()}");
            }

            var length = await _stream.ReadAsync(buffer);
            answer.Append(length == 0 ? throw new IOException("IMAP: the connection was closed.") : Encoding.Latin1.GetString(buffer, 0, length));
        }

        throw new InvalidOperationException();
    }

    [GeneratedRegex(@"text/calendar;\s*(?:charset=[^;]*;\s*)?method=""?(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex Method();

    [GeneratedRegex(@"\* SEARCH([ \d]*)")]
    private static partial Regex SearchResult();
}
