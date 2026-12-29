using System.Net.Sockets;
using System.Security.Cryptography;
using Cowlook.Core.Configuration;
using Cowlook.Core.Credentials;
using Cowlook.Core.Diagnostics;
using Cowlook.Core.Errors;
using Cowlook.Core.Mail;

namespace Cowlook.Providers.Imap;

internal sealed class SmtpTransport(ServerConnectors connectors, IProtocolTrace? trace = null) : IMailTransport
{
    /// <summary>What cowlook calls itself. It reveals no host name of the installation.</summary>
    private const string OwnName = "cowlook.invalid";

    /// <summary>The session has shorter limits for its answers. This one is for a server that does not take the message.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromMinutes(11);

    public async Task<SubmissionResult> SubmitAsync(
        BackEndCredential credential, Submission submission, Func<Task> beforeData, CancellationToken cancellationToken)
    {
        var hasBegun = false;
        try
        {
            await using var session = await OpenAsync(credential, cancellationToken);
            var reply = await session.MailFromAsync(submission.From, submission.Size, cancellationToken);
            if (!reply.IsPositive)
            {
                return Refuse(reply, SubmissionProblem.SenderRefused);
            }

            var refused = new List<(string Address, SmtpReply Reply)>();
            foreach (var recipient in submission.Recipients)
            {
                reply = await session.CommandAsync($"RCPT TO:<{recipient}>", cancellationToken);
                if (!reply.IsPositive)
                {
                    refused.Add((recipient, reply));
                }
            }

            if (refused.Count != 0)
            {
                // The session ends without a message, so nobody receives one.
                return Refuse(refused);
            }

            reply = await session.CommandAsync("DATA", cancellationToken);
            if (reply.Code != 354)
            {
                return Refuse(reply, SubmissionProblem.ContentRefused);
            }

            await beforeData();
            hasBegun = true;
            reply = await session.SendDataAsync(submission.Message);
            return reply.IsPositive ? new(SubmissionOutcome.Accepted, reply.Display) : Refuse(reply, SubmissionProblem.ContentRefused);
        }
        catch (CredentialRefusedException exception)
        {
            return new(SubmissionOutcome.CredentialRefused, exception.Message);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or IOException or SocketException or OperationCanceledException)
        {
            return new(hasBegun ? SubmissionOutcome.Unknown : SubmissionOutcome.Postponed, exception.Message);
        }
    }

    public async Task<ProbeResult> ProbeAsync(BackEndCredential credential, string candidate, string ownAddress, CancellationToken cancellationToken)
    {
        try
        {
            await using var session = await OpenAsync(credential, cancellationToken);
            var (isAllowed, reply) = await AskAsync(session, candidate, ownAddress, cancellationToken);
            if (isAllowed != true)
            {
                return new(isAllowed, reply, isAllowed is null ? null : true);
            }

            // A server that takes this one as well takes everything.
            var control = $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant()}@sender-check.invalid";
            return new(true, reply, (await AskAsync(session, control, ownAddress, cancellationToken)).IsAllowed is { } isControlAllowed ? !isControlAllowed : null);
        }
        catch (Exception exception) when (exception is BackEndUnavailableException or CredentialRefusedException or IOException or SocketException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new(null, exception.Message);
        }
    }

    public async Task<long> GetMaxSizeAsync(string backEndId, CancellationToken cancellationToken)
    {
        try
        {
            var (stream, secure) = await ConnectAsync(backEndId, cancellationToken);
            await using var session = new SmtpSession(stream, trace: null);
            await session.GreetAsync(OwnName, cancellationToken, secure);
            return session.MaxSize;
        }
        catch (Exception exception) when (exception is IOException or SocketException)
        {
            throw new BackEndUnavailableException(exception.Message, exception);
        }
    }

    private async Task<SmtpSession> OpenAsync(BackEndCredential credential, CancellationToken cancellationToken)
    {
        var (stream, secure) = await ConnectAsync(credential.BackEndId, cancellationToken);
        var session = new SmtpSession(stream, trace?.Open(credential.UserName, "smtp"));
        try
        {
            await session.OpenAsync(credential, OwnName, cancellationToken, secure);
            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    private async Task<(Stream Stream, Func<Stream, CancellationToken, Task<Stream>>? Secure)> ConnectAsync(string backEndId, CancellationToken cancellationToken)
    {
        var connector = connectors.Get(backEndId);
        var endpoint = connector.Server.Smtp;
        return (await connector.OpenAsync(endpoint, Silence, cancellationToken),
            endpoint.Security == TransportSecurity.StartTls ? (open, token) => connector.SecureAsync(open, endpoint, token) : null);
    }

    /// <summary>The recipient is the mailbox itself, so a refusal can only mean the sender.</summary>
    private static async Task<(bool? IsAllowed, string Reply)> AskAsync(
        SmtpSession session, string candidate, string ownAddress, CancellationToken cancellationToken)
    {
        var reply = await session.MailFromAsync(candidate, size: null, cancellationToken);
        reply = reply.IsPositive ? await session.CommandAsync($"RCPT TO:<{ownAddress}>", cancellationToken) : reply;
        await session.CommandAsync("RSET", cancellationToken);
        return (reply.IsPositive ? true : reply.IsTemporary ? null : IsAboutSender(reply) ? false : null, reply.Display);
    }

    private static bool IsAboutSender(SmtpReply reply) =>
        reply.HasStatus("5.7.") || reply.HasStatus("5.1.7") || reply.HasStatus("5.1.8") || reply.Text.Contains("sender", StringComparison.OrdinalIgnoreCase);

    private static SubmissionResult Refuse(List<(string Address, SmtpReply Reply)> refused)
    {
        // Postfix tells that it does not like the sender only when the first recipient comes.
        if (refused.All(item => IsAboutSender(item.Reply) && item.Reply.Text.Contains("sender", StringComparison.OrdinalIgnoreCase)))
        {
            return Refuse(refused[0].Reply, SubmissionProblem.SenderRefused);
        }

        if (refused.Any(item => item.Reply.HasStatus("5.5.3") || item.Reply.Code == 452))
        {
            return new(SubmissionOutcome.Refused, refused[0].Reply.Display, SubmissionProblem.TooManyRecipients);
        }

        var isTemporary = refused.All(item => item.Reply.IsTemporary);
        return new(isTemporary ? SubmissionOutcome.Postponed : SubmissionOutcome.Refused, refused[0].Reply.Display, SubmissionProblem.RecipientRefused,
            [.. refused.Where(item => isTemporary || !item.Reply.IsTemporary).Select(item => item.Address)]);
    }

    private static SubmissionResult Refuse(SmtpReply reply, SubmissionProblem problem) => new(
        reply.IsTemporary ? SubmissionOutcome.Postponed : SubmissionOutcome.Refused, reply.Display,
        reply.Code == 552 || reply.HasStatus("5.3.4") ? SubmissionProblem.TooLarge : problem);
}
