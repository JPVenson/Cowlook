using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Rules;

namespace Cowlook.Providers.Sieve.Protocol;

/// <summary>ManageSieve (RFC 5804) over one TCP connection. Not for concurrent use.</summary>
internal sealed class ManageSieveClient : IManageSieveClient
{
    private readonly Socket _socket;
    private readonly ManageSieveLimits _limits;
    private readonly TimeProvider _clock;
    private Stream _stream;
    private ManageSieveReader _reader;
    private bool _isUsable = true;

    private ManageSieveClient(Socket socket, ManageSieveLimits limits, TimeProvider clock)
    {
        _socket = socket;
        _limits = limits;
        _clock = clock;
        _stream = Stream.Null;
        _reader = new ManageSieveReader(_stream, limits);
    }

    /// <summary>Null if nobody wants to know what is said here.</summary>
    public ITraceWriter? Trace { get; set; }

    public ManageSieveCapabilities Capabilities { get; private set; } = ManageSieveCapabilities.None;

    /// <summary>
    /// Connects and secures the connection as <paramref name="account"/> demands. No credential is involved yet.
    /// </summary>
    public static async Task<ManageSieveClient> ConnectAsync(
        FilterAccount account, ManageSieveLimits limits, TimeProvider clock, CancellationToken cancellationToken)
    {
        var tls = account.Security == FilterTransportSecurity.NoneForDevelopment
            ? null
            : CertificateCheck.OptionsFor(account.Endpoint.ServerName ?? account.Endpoint.Host, account.Endpoint.Host, account.TrustAnchorFile);
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        var client = new ManageSieveClient(socket, limits, clock);
        try
        {
            await client.GuardAsync(limits.Connect, async token =>
            {
                await socket.ConnectAsync(account.Endpoint.Host, account.Endpoint.Port, token);
                client._stream = new NetworkStream(socket, ownsSocket: false);
                client._reader = new ManageSieveReader(client._stream, limits);
                client.TakeCapabilities(await client.ReadAsync(token));
                if (tls is not null)
                {
                    await client.StartTlsAsync(tls, token);
                }

                return true;
            }, cancellationToken);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    /// <summary>Logs in with SASL PLAIN. The caller has checked that the connection may carry a password.</summary>
    public async Task AuthenticateAsync(FilterCredential credential, CancellationToken cancellationToken)
    {
        if (!Capabilities.SaslMechanisms.Contains("PLAIN"))
        {
            throw new ManageSieveException(ManageSieveError.AuthenticationFailed, "The ManageSieve server does not accept passwords.");
        }

        var secret = Encoding.UTF8.GetBytes($"\0{credential.LoginName}\0{credential.Password}");
        try
        {
            var response = await SendAsync(
                new ManageSieveCommand("AUTHENTICATE").Text("PLAIN").Secret(Convert.ToBase64String(secret)), cancellationToken);
            if (response.Status == ResponseStatus.No)
            {
                throw response.HasCode("TRYLATER")
                    ? Refusal(response)
                    : new ManageSieveException(ManageSieveError.AuthenticationFailed, "The ManageSieve server refused the login.", response.Text);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        // What a user may do can differ from what the greeting said.
        Capabilities = ManageSieveCapabilities.Parse(await ExpectOkAsync(new ManageSieveCommand("CAPABILITY"), cancellationToken));
    }

    public async Task<IReadOnlyList<SieveScriptInfo>> ListScriptsAsync(CancellationToken cancellationToken)
    {
        var response = await ExpectOkAsync(new ManageSieveCommand("LISTSCRIPTS"), cancellationToken);
        return
        [
            .. response.Lines.Select(line => new SieveScriptInfo(
                ManageSieveResponse.Decode(line[0]),
                line.Count > 1 && ManageSieveResponse.Decode(line[1]).Equals("ACTIVE", StringComparison.OrdinalIgnoreCase)))
        ];
    }

    public async Task<ReadOnlyMemory<byte>> GetScriptAsync(string name, CancellationToken cancellationToken)
    {
        var response = await ExpectOkAsync(new ManageSieveCommand("GETSCRIPT").Text(name), cancellationToken);
        return response.Lines is [[var content]]
            ? content
            : throw Broken(new ManageSieveException(ManageSieveError.Protocol, "The ManageSieve server sent no script."));
    }

    public async Task<bool> HaveSpaceAsync(string name, long size, CancellationToken cancellationToken)
    {
        var response = await SendAsync(new ManageSieveCommand("HAVESPACE").Text(name).Number(size), cancellationToken);
        return response.Status == ResponseStatus.Ok || (response.HasCode("QUOTA") ? false : throw Refusal(response));
    }

    public Task<SieveCheckResult> CheckScriptAsync(ReadOnlyMemory<byte> script, CancellationToken cancellationToken) =>
        SubmitAsync(new ManageSieveCommand("CHECKSCRIPT").Literal(script), cancellationToken);

    public Task<SieveCheckResult> PutScriptAsync(string name, ReadOnlyMemory<byte> script, CancellationToken cancellationToken) =>
        SubmitAsync(new ManageSieveCommand("PUTSCRIPT").Text(name).Literal(script), cancellationToken);

    public Task SetActiveAsync(string name, CancellationToken cancellationToken) =>
        ExpectOkAsync(new ManageSieveCommand("SETACTIVE").Text(name), cancellationToken);

    public Task RenameScriptAsync(string name, string newName, CancellationToken cancellationToken) =>
        ExpectOkAsync(new ManageSieveCommand("RENAMESCRIPT").Text(name).Text(newName), cancellationToken);

    public Task DeleteScriptAsync(string name, CancellationToken cancellationToken) =>
        ExpectOkAsync(new ManageSieveCommand("DELETESCRIPT").Text(name), cancellationToken);

    public async Task LogoutAsync()
    {
        if (!_isUsable)
        {
            return;
        }

        try
        {
            await GuardAsync(_limits.Logout, async token =>
            {
                await _stream.WriteAsync(new ManageSieveCommand("LOGOUT").ToBytes(), token);
                return await _reader.ReadResponseAsync(token);
            }, CancellationToken.None);
        }
        catch (ManageSieveException)
        {
            // The work is done, and the connection is closed anyway.
        }

        _isUsable = false;
    }

    public async ValueTask DisposeAsync()
    {
        _isUsable = false;
        await _stream.DisposeAsync();
        _socket.Dispose();
    }

    private async Task StartTlsAsync(SslClientAuthenticationOptions options, CancellationToken cancellationToken)
    {
        if (!Capabilities.StartTls)
        {
            throw new ManageSieveException(ManageSieveError.Insecure, "The ManageSieve server offers no STARTTLS.");
        }

        await _stream.WriteAsync(new ManageSieveCommand("STARTTLS").ToBytes(), cancellationToken);
        var response = await ReadAsync(cancellationToken);
        if (response.Status != ResponseStatus.Ok)
        {
            throw new ManageSieveException(ManageSieveError.Insecure, "The ManageSieve server refused STARTTLS.", response.Text);
        }

        // Plain text that follows the answer would be taken for part of the protected dialogue.
        if (_reader.HasBufferedData)
        {
            throw new ManageSieveException(ManageSieveError.Insecure, "The ManageSieve server sent unprotected data after STARTTLS.");
        }

        var secured = new SslStream(_stream, leaveInnerStreamOpen: false);
        _stream = secured;
        try
        {
            await secured.AuthenticateAsClientAsync(options, cancellationToken);
        }
        catch (AuthenticationException exception)
        {
            throw new ManageSieveException(
                ManageSieveError.Insecure, "The certificate of the ManageSieve server is not valid for its name or not trusted.", inner: exception);
        }

        // Everything known so far was unprotected. The server announces itself again.
        _reader = new ManageSieveReader(secured, _limits);
        TakeCapabilities(await ReadAsync(cancellationToken));
    }

    private void TakeCapabilities(ManageSieveResponse response) => Capabilities = response.Status == ResponseStatus.Ok
        ? ManageSieveCapabilities.Parse(response)
        : throw new ManageSieveException(ManageSieveError.Unavailable, "The ManageSieve server refused the connection.", response.Text);

    private async Task<SieveCheckResult> SubmitAsync(ManageSieveCommand command, CancellationToken cancellationToken)
    {
        var response = await SendAsync(command, cancellationToken);
        if (response.Status == ResponseStatus.Ok)
        {
            return new(IsAccepted: true, response.HasCode("WARNINGS") ? response.Text : "");
        }

        // A refused script has no code, only text. Every code means something else than the script.
        return response.Code is null ? new(IsAccepted: false, response.Text) : throw Refusal(response);
    }

    private async Task<ManageSieveResponse> ExpectOkAsync(ManageSieveCommand command, CancellationToken cancellationToken)
    {
        var response = await SendAsync(command, cancellationToken);
        return response.Status == ResponseStatus.Ok ? response : throw Refusal(response);
    }

    private Task<ManageSieveResponse> SendAsync(ManageSieveCommand command, CancellationToken cancellationToken)
    {
        if (!_isUsable)
        {
            throw new ManageSieveException(ManageSieveError.Unavailable, "The connection to the ManageSieve server is closed.");
        }

        return GuardAsync(_limits.Command, async token =>
        {
            Trace?.WriteClient(command.Shown);
            await _stream.WriteAsync(command.ToBytes(), token);
            return await ReadAsync(token);
        }, cancellationToken);
    }

    private async Task<ManageSieveResponse> ReadAsync(CancellationToken cancellationToken)
    {
        var response = await _reader.ReadResponseAsync(cancellationToken);
        Trace?.WriteServer($"{response.Status}{(response.Code is { } code ? $" ({code})" : "")} {response.Text.ReplaceLineEndings(" | ")}");
        return response.Status == ResponseStatus.Bye
            ? throw new ManageSieveException(ManageSieveError.Unavailable, "The ManageSieve server ended the connection.", response.Text)
            : response;
    }

    /// <summary>Applies the time limit and turns every failure of the transport into one exception.</summary>
    private async Task<T> GuardAsync<T>(TimeSpan limit, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        using var timer = new CancellationTokenSource(limit, _clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
        try
        {
            return await action(linked.Token);
        }
        catch (ManageSieveException exception)
        {
            throw Broken(exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Broken(new ManageSieveException(ManageSieveError.Unavailable, "The ManageSieve server did not answer in time.", inner: exception));
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            throw Broken(new ManageSieveException(ManageSieveError.Unavailable, "The connection to the ManageSieve server failed.", inner: exception));
        }
        catch
        {
            _isUsable = false;
            throw;
        }
    }

    // After any of these the two sides no longer agree on where an answer starts.
    private ManageSieveException Broken(ManageSieveException exception)
    {
        _isUsable = false;
        return exception;
    }

    private static ManageSieveException Refusal(ManageSieveResponse response)
    {
        var error = response switch
        {
            _ when response.HasCode("QUOTA") => ManageSieveError.Quota,
            _ when response.HasCode("NONEXISTENT") => ManageSieveError.NonExistent,
            _ when response.HasCode("ALREADYEXISTS") => ManageSieveError.AlreadyExists,
            _ when response.HasCode("ACTIVE") => ManageSieveError.Active,
            _ when response.HasCode("TRYLATER") => ManageSieveError.Unavailable,
            _ => ManageSieveError.Refused
        };
        return new ManageSieveException(error, $"The ManageSieve server refused a command ({response.Code ?? "no code"}).", response.Text);
    }
}
