using System.Buffers;
using System.Globalization;
using System.Text;
using Cowlook.Core.Credentials;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Errors;

namespace Cowlook.Providers.Imap;

/// <summary>
/// The dialogue of a submission. cowlook leads it itself, because three things matter that a library hides: the message leaves
/// exactly as it was stored, the moment before its first byte is known, and nobody receives anything unless everybody does.
/// </summary>
internal sealed class SmtpSession(Stream stream, ITraceWriter? trace) : IAsyncDisposable
{
    private const int MaxReplyLength = 64 * 1024;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(60);

    /// <summary>A filter for spam or viruses may take its time after the message.</summary>
    private static readonly TimeSpan DataTimeout = TimeSpan.FromMinutes(10);

    private readonly byte[] _buffer = new byte[4096];
    private int _start;
    private int _end;

    public IReadOnlyList<string> Extensions { get; private set; } = [];

    /// <summary>The largest message the server takes, or 0 if it names no limit.</summary>
    public long MaxSize => Extensions.FirstOrDefault(extension => extension.StartsWith("SIZE ", StringComparison.Ordinal)) is { } size
        && long.TryParse(size.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) ? bytes : 0;

    /// <param name="secure">Encrypts the connection as soon as the server agrees, or null if nothing is left to do.</param>
    public async Task GreetAsync(string ownName, CancellationToken cancellationToken, Func<Stream, CancellationToken, Task<Stream>>? secure = null)
    {
        Expect(await ReadAsync(CommandTimeout, cancellationToken));
        await SayHelloAsync(ownName, cancellationToken);
        if (secure is null)
        {
            return;
        }

        if (!Extensions.Contains("STARTTLS"))
        {
            // Somebody in between can take the offer away. Whoever goes on would show them the password.
            throw new BackEndUnavailableException("The mail server does not offer an encrypted connection, and without it nothing is sent.");
        }

        Expect(await CommandAsync("STARTTLS", cancellationToken));
        if (_start != _end)
        {
            throw new BackEndUnavailableException("Something was said before the connection was encrypted. It cannot be trusted.");
        }

        stream = await secure(stream, cancellationToken);

        // What was said before does not count (RFC 3207, section 4.2).
        await SayHelloAsync(ownName, cancellationToken);
    }

    /// <summary>Greets the server and signs in. There is no way around signing in.</summary>
    /// <exception cref="CredentialRefusedException">The server does not accept the credential.</exception>
    public async Task OpenAsync(BackEndCredential credential, string ownName, CancellationToken cancellationToken, Func<Stream, CancellationToken, Task<Stream>>? secure = null)
    {
        await GreetAsync(ownName, cancellationToken, secure);
        var mechanism = credential.IsToken ? "XOAUTH2" : "PLAIN";
        if (!Extensions.Any(extension => extension.StartsWith("AUTH ", StringComparison.Ordinal) && extension.Split(' ').Contains(mechanism)))
        {
            throw new BackEndUnavailableException("The mail server does not offer to sign in, and without it nothing is sent.");
        }

        var secret = credential.IsToken ? $"user={credential.UserName}\u0001auth=Bearer {credential.Password}\u0001\u0001" : $"\0{credential.UserName}\0{credential.Password}";
        var reply = await CommandAsync($"AUTH {mechanism} {Convert.ToBase64String(Encoding.UTF8.GetBytes(secret))}", cancellationToken);
        if (credential.IsToken && reply.Code == 334)
        {
            // It explains why, and gives the verdict only after an answer to that.
            reply = await CommandAsync("", cancellationToken);
        }

        if (reply.Code == 535)
        {
            throw new CredentialRefusedException("The mail server refused the credential for sending.");
        }

        Expect(reply);
    }

    public async Task<SmtpReply> CommandAsync(string command, CancellationToken cancellationToken)
    {
        if (command.Any(char.IsControl))
        {
            // Addresses are checked before. This is for the day on which somebody forgets it: a line break would begin another command.
            throw new ArgumentException("A command is one line.", nameof(command));
        }

        trace?.WriteClient(command.StartsWith("AUTH", StringComparison.Ordinal) ? "AUTH ***" : command);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"{command}\r\n"), cancellationToken);
        await stream.FlushAsync(cancellationToken);
        return await ReadAsync(CommandTimeout, cancellationToken);
    }

    public Task<SmtpReply> MailFromAsync(string address, long? size, CancellationToken cancellationToken) => CommandAsync(
        $"MAIL FROM:<{address}>{(size is not null && Extensions.Any(extension => extension.StartsWith("SIZE", StringComparison.Ordinal)) ? string.Create(CultureInfo.InvariantCulture, $" SIZE={size}") : "")}",
        cancellationToken);

    /// <summary>Sends the message as it is and doubles the dots that begin a line.</summary>
    public async Task<SmtpReply> SendDataAsync(Stream message)
    {
        var input = ArrayPool<byte>.Shared.Rent(32 * 1024);
        var output = ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            var isLineStart = true;
            var sent = 0L;
            int read;
            while ((read = await message.ReadAsync(input)) != 0)
            {
                var length = 0;
                for (var index = 0; index < read; index++)
                {
                    if (isLineStart && input[index] == '.')
                    {
                        output[length++] = (byte)'.';
                    }

                    output[length++] = input[index];
                    isLineStart = input[index] == '\n';
                }

                await stream.WriteAsync(output.AsMemory(0, length));
                sent += length;
            }

            trace?.WriteClient($"(the message, {sent} bytes)");

            await stream.WriteAsync(Encoding.ASCII.GetBytes(isLineStart ? ".\r\n" : "\r\n.\r\n"));
            await stream.FlushAsync();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(input);
            ArrayPool<byte>.Shared.Return(output);
        }

        return await ReadAsync(DataTimeout, CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await stream.WriteAsync("QUIT\r\n"u8.ToArray(), limit.Token);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
        {
            // It is gone either way.
        }

        await stream.DisposeAsync();
    }

    private async Task SayHelloAsync(string ownName, CancellationToken cancellationToken)
    {
        var greeting = await CommandAsync($"EHLO {ownName}", cancellationToken);
        Expect(greeting);
        Extensions = [.. greeting.Text.Split('\n').Skip(1).Select(line => line.Trim().ToUpperInvariant())];
    }

    private static void Expect(SmtpReply reply)
    {
        if (!reply.IsPositive)
        {
            throw new BackEndUnavailableException($"The mail server refused the session: {reply.Display}");
        }
    }

    private async Task<SmtpReply> ReadAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        var text = new StringBuilder();
        while (true)
        {
            var line = await ReadLineAsync(limit.Token);
            if (line.Length < 3 || !int.TryParse(line.AsSpan(0, 3), NumberStyles.None, CultureInfo.InvariantCulture, out var code) || text.Length > MaxReplyLength)
            {
                throw new IOException("The mail server does not speak SMTP.");
            }

            text.Append(text.Length == 0 ? "" : "\n").Append(line.Length > 4 ? line[4..] : "");
            if (line.Length == 3 || line[3] != '-')
            {
                var reply = new SmtpReply(code, text.ToString());
                trace?.WriteServer($"{reply.Code} {reply.Text.ReplaceLineEndings(" | ")}");
                return reply;
            }
        }
    }

    private async Task<string> ReadLineAsync(CancellationToken cancellationToken)
    {
        var line = new StringBuilder();
        while (true)
        {
            while (_start < _end)
            {
                var sign = (char)_buffer[_start++];
                if (sign == '\n')
                {
                    return line.ToString().TrimEnd('\r');
                }

                line.Append(sign);
                if (line.Length > MaxReplyLength)
                {
                    throw new IOException("The mail server's answer has no end.");
                }
            }

            (_start, _end) = (0, await stream.ReadAsync(_buffer, cancellationToken));
            if (_end == 0)
            {
                throw new IOException("The mail server closed the connection.");
            }
        }
    }
}
