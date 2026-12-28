using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Cowlook.Core.Configuration;
using Cowlook.Core.Identifiers;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Tests;

/// <summary>A TCP server that plays one side of a conversation, however absurd it is.</summary>
internal sealed partial class FakeServer : IAsyncDisposable
{
    public const string PlainGreeting = "\"IMPLEMENTATION\" \"Fake\"\r\n\"SIEVE\" \"fileinto vacation\"\r\n\"SASL\" \"PLAIN LOGIN\"\r\n\"VERSION\" \"1.0\"\r\nOK \"ready\"\r\n";
    public const string TlsGreeting = "\"SIEVE\" \"unprotected\"\r\n\"SASL\" \"\"\r\n\"STARTTLS\"\r\n\"VERSION\" \"1.0\"\r\nOK\r\n";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _conversation;
    private Stream _stream = Stream.Null;

    public FakeServer(Func<FakeServer, Task> conversation)
    {
        _listener.Start();
        _conversation = Task.Run(async () =>
        {
            using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            _stream = client.GetStream();
            await conversation(this);
        });
    }

    /// <summary>Every command as it arrived, literals included.</summary>
    public List<string> Commands { get; } = [];

    public FilterAccount Account => new(
        AccountId.New(),
        new EndpointOptions("127.0.0.1", ((IPEndPoint)_listener.LocalEndpoint).Port),
        _ => ValueTask.FromResult(new FilterCredential("anna@example.org", "päss")))
    {
        Security = FilterTransportSecurity.NoneForDevelopment
    };

    public async Task SendAsync(string text) => await SendAsync(Encoding.UTF8.GetBytes(text));

    public async Task SendAsync(byte[] bytes)
    {
        await _stream.WriteAsync(bytes, _stop.Token);
        await _stream.FlushAsync(_stop.Token);
    }

    public async Task<string> ReceiveAsync()
    {
        var bytes = new List<byte>();
        var one = new byte[1];
        while (true)
        {
            await _stream.ReadExactlyAsync(one, _stop.Token);
            bytes.Add(one[0]);
            if (one[0] != '\n')
            {
                continue;
            }

            var literal = LiteralSize().Match(Encoding.Latin1.GetString([.. bytes.TakeLast(20)]));
            if (!literal.Success)
            {
                var command = Encoding.UTF8.GetString([.. bytes]);
                Commands.Add(command);
                return command;
            }

            var content = new byte[int.Parse(literal.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)];
            await _stream.ReadExactlyAsync(content, _stop.Token);
            bytes.AddRange(content);
        }
    }

    /// <summary>Waits for a command and answers it.</summary>
    public async Task AnswerAsync(string answer)
    {
        await ReceiveAsync();
        await SendAsync(answer);
    }

    /// <summary>Greets, takes the login and announces the capabilities again.</summary>
    public async Task LogInAsync()
    {
        await SendAsync(PlainGreeting);
        await AnswerAsync("OK\r\n");
        await AnswerAsync("\"SIEVE\" \"fileinto body\"\r\n\"MAXREDIRECTS\" \"100\"\r\n\"VERSION\" \"1.0\"\r\nOK\r\n");
    }

    public async Task SecureAsync(X509Certificate2 certificate)
    {
        var secured = new SslStream(_stream);
        _stream = secured;
        await secured.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, _stop.Token);
    }

    /// <summary>Keeps the connection open and silent.</summary>
    public Task SleepAsync() => Task.Delay(Timeout.Infinite, _stop.Token);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        try
        {
            await _conversation.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception exception) when (exception is OperationCanceledException or IOException or System.Security.Authentication.AuthenticationException or EndOfStreamException or SocketException)
        {
            // The client went away, as it should.
        }

        _listener.Dispose();
        _stop.Dispose();
    }

    [GeneratedRegex(@"\{(\d+)\+\}\r\n$")]
    private static partial Regex LiteralSize();
}
