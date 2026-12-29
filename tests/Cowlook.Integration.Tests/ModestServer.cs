using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Cowlook.Core.Configuration;

namespace Cowlook.Integration.Tests;

/// <summary>
/// Stands between cowlook and the Dovecot of the tests and hides some of what it can do. Most mail servers can do less than Dovecot, and
/// clients believe what a server says about itself.
/// </summary>
internal sealed class ModestServer : IDisposable
{
    /// <summary>What a plain IMAP server does without.</summary>
    public static readonly string[] Usual = ["QRESYNC", "CONDSTORE", "IDLE", "MOVE", "UIDPLUS", "LIST-STATUS", "PREVIEW", "PREVIEW=FUZZY", "ESEARCH"];

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Func<EndpointOptions> _target;
    private readonly string[] _hidden;

    /// <summary>If it is set, nobody signs in with a password. Whoever has a valid token gets in.</summary>
    public Func<string, string, bool>? TakesToken { get; init; }

    /// <summary>Says that every folder of a person belongs below the inbox, as Courier and older Cyrus servers want it (RFC 2342).</summary>
    public bool KeepsAllBelowInbox { get; init; }

    /// <summary>Addresses for which the server has no time, and says that this will pass (RFC 5530).</summary>
    public ConcurrentDictionary<string, bool> Busy { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Addresses whose owner has not switched on IMAP.</summary>
    public ConcurrentDictionary<string, bool> Closed { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ModestServer(Func<EndpointOptions> target, params string[] hidden)
    {
        (_target, _hidden) = (target, hidden);
        _listener.Start();
        Endpoint = new("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port) { Security = TransportSecurity.None };
        _ = AcceptAsync();
    }

    public EndpointOptions Endpoint { get; }

    public void Dispose() => _listener.Dispose();

    private async Task AcceptAsync()
    {
        while (true)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = Task.Run(() => ServeAsync(client));
            }
            catch (Exception exception) when (exception is ObjectDisposedException or SocketException)
            {
                return;
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var near = client;
        using var far = new TcpClient();
        try
        {
            await far.ConnectAsync(_target().Host, _target().Port);
            using var end = new CancellationTokenSource();
            var questions = AskAsync(near.GetStream(), far.GetStream(), end.Token);
            var answers = AnswerAsync(far.GetStream(), near.GetStream(), end.Token);
            await Task.WhenAny(questions, answers);
            await end.CancelAsync();
            await Task.WhenAll(questions, answers).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            // One side has gone.
        }
    }

    /// <summary>Passes the questions on. Until somebody has signed in it reads them, and shows a password in place of the token.</summary>
    private async Task AskAsync(NetworkStream from, NetworkStream to, CancellationToken cancellationToken)
    {
        for (var isIn = false; !isIn;)
        {
            var line = new StringBuilder();
            var one = new byte[1];
            while (line.Length == 0 || line[^1] != '\n')
            {
                if (await from.ReadAsync(one, cancellationToken) == 0)
                {
                    return;
                }

                line.Append((char)one[0]);
            }

            if (line.ToString().TrimEnd().Split(' ') is not [var tag, "AUTHENTICATE", var mechanism, var secret])
            {
                await to.WriteAsync(Encoding.Latin1.GetBytes(line.ToString()), cancellationToken);
                continue;
            }

            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(secret)).Split('\u0001', '\0');
            var user = mechanism == "XOAUTH2" ? parts[0]["user=".Length..] : parts[1];
            isIn = !Busy.ContainsKey(user) && !Closed.ContainsKey(user) && (TakesToken is null || (mechanism == "XOAUTH2" && TakesToken(user, parts[1]["auth=Bearer ".Length..])));
            await (isIn
                ? to.WriteAsync(Encoding.Latin1.GetBytes(TakesToken is null ? line.ToString() : $"{tag} AUTHENTICATE PLAIN {Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0{user}\0{MailServer.Password}"))}\r\n"), cancellationToken)
                : from.WriteAsync(Encoding.Latin1.GetBytes($"{tag} NO {(Busy.ContainsKey(user) ? "[UNAVAILABLE] Temporary authentication failure." : "AUTHENTICATE failed.")}\r\n"), cancellationToken));
        }

        await from.CopyToAsync(to, cancellationToken);
    }

    private async Task AnswerAsync(NetworkStream from, NetworkStream to, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        var line = new MemoryStream();
        int read;
        while ((read = await from.ReadAsync(buffer, cancellationToken)) != 0)
        {
            using var output = new MemoryStream();
            for (var index = 0; index < read; index++)
            {
                line.WriteByte(buffer[index]);
                if (buffer[index] == '\n')
                {
                    output.Write(Hide(line.ToArray()));
                    line.SetLength(0);
                }
            }

            await to.WriteAsync(output.ToArray(), cancellationToken);
        }
    }

    private byte[] Hide(byte[] line)
    {
        var text = Encoding.Latin1.GetString(line);
        if (KeepsAllBelowInbox && text.StartsWith("* NAMESPACE ", StringComparison.Ordinal))
        {
            return "* NAMESPACE ((\"INBOX/\" \"/\")) NIL NIL\r\n"u8.ToArray();
        }

        if (!text.Contains("CAPABILITY ", StringComparison.Ordinal))
        {
            return line;
        }

        var bracket = text.IndexOf(']', StringComparison.Ordinal);
        var end = bracket > 0 ? text[bracket..] : "\r\n";
        var words = (bracket > 0 ? text[..bracket] : text.TrimEnd()).Split(' ').Where(word => !_hidden.Contains(word, StringComparer.OrdinalIgnoreCase))
            .Select(word => TakesToken is not null && word.Equals("AUTH=PLAIN", StringComparison.OrdinalIgnoreCase) ? "AUTH=XOAUTH2" : word);
        return Encoding.Latin1.GetBytes(string.Join(' ', words) + end);
    }
}
