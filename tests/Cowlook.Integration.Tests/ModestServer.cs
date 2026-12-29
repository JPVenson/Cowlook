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
            var questions = near.GetStream().CopyToAsync(far.GetStream(), end.Token);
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
        if (!text.Contains("CAPABILITY ", StringComparison.Ordinal))
        {
            return line;
        }

        var bracket = text.IndexOf(']', StringComparison.Ordinal);
        var end = bracket > 0 ? text[bracket..] : "\r\n";
        var words = (bracket > 0 ? text[..bracket] : text.TrimEnd()).Split(' ').Where(word => !_hidden.Contains(word, StringComparer.OrdinalIgnoreCase));
        return Encoding.Latin1.GetBytes(string.Join(' ', words) + end);
    }
}
