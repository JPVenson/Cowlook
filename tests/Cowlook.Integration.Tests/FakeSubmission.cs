using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Cowlook.Integration.Tests;

/// <summary>
/// A submission server that behaves as an address asks for. A real one refuses and breaks only by chance, and the rig tests
/// cover the real one. Behaviour by domain: <c>denied.test</c> as sender is refused like Postfix does it, <c>nobody.test</c> as
/// recipient does not exist, <c>busy.test</c> is refused for now, <c>broken.test</c> loses the connection after the message.
/// </summary>
internal sealed class FakeSubmission : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly long _maxSize;

    public FakeSubmission(long maxSize = 104857600)
    {
        _maxSize = maxSize;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptAsync();
    }

    public int Port { get; }

    /// <summary>Everything a session handed over completely, by sender.</summary>
    public ConcurrentQueue<(string UserName, string From, string[] Recipients, string Data)> Received { get; } = new();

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
        using var connection = client;
        var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.Latin1);
        await ReplyAsync("220 fake ESMTP");
        var (userName, from, recipients) = ("", "", new List<string>());
        while (await reader.ReadLineAsync() is { } line)
        {
            var domain = line.Contains('<', StringComparison.Ordinal) ? line[(line.LastIndexOf('@') + 1)..line.IndexOf('>', StringComparison.Ordinal)] : "";
            switch (line.Split(' ', ':')[0].ToUpperInvariant())
            {
                case "EHLO":
                    await ReplyAsync($"250-fake\r\n250-SIZE {_maxSize}\r\n250-AUTH PLAIN LOGIN\r\n250 8BITMIME");
                    break;
                case "AUTH":
                    userName = Encoding.UTF8.GetString(Convert.FromBase64String(line.Split(' ')[2])).Split('\0')[1];
                    await ReplyAsync("235 2.7.0 ok");
                    break;
                case "MAIL":
                    from = line[(line.IndexOf('<', StringComparison.Ordinal) + 1)..line.IndexOf('>', StringComparison.Ordinal)];
                    recipients.Clear();
                    await ReplyAsync("250 2.1.0 ok");
                    break;
                case "RCPT":
                    if (from.EndsWith("@denied.test", StringComparison.Ordinal) || from.EndsWith(".invalid", StringComparison.Ordinal))
                    {
                        await ReplyAsync($"553 5.7.1 <{from}>: Sender address rejected: not owned by user {userName}");
                    }
                    else if (domain is "nobody.test" or "busy.test")
                    {
                        await ReplyAsync(domain == "busy.test" ? "451 4.3.0 try again" : "550 5.1.1 no such person");
                    }
                    else
                    {
                        recipients.Add(line[(line.IndexOf('<', StringComparison.Ordinal) + 1)..line.IndexOf('>', StringComparison.Ordinal)]);
                        await ReplyAsync("250 2.1.5 ok");
                    }

                    break;
                case "DATA":
                    await ReplyAsync("354 go on");
                    var data = new StringBuilder();
                    while (await reader.ReadLineAsync() is { } text && text != ".")
                    {
                        data.Append(text.StartsWith('.') ? text[1..] : text).Append("\r\n");
                    }

                    Received.Enqueue((userName, from, [.. recipients], data.ToString()));
                    if (recipients.Any(recipient => recipient.EndsWith("@broken.test", StringComparison.Ordinal)))
                    {
                        return;
                    }

                    await ReplyAsync("250 2.0.0 queued");
                    break;
                case "QUIT":
                    return;
                default:
                    await ReplyAsync("250 2.0.0 ok");
                    break;
            }
        }

        async Task ReplyAsync(string text) => await stream.WriteAsync(Encoding.ASCII.GetBytes(text + "\r\n"));
    }
}
