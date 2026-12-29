using Cowlook.Core.Credentials;

namespace Cowlook.Core.Mail;

/// <summary>Hands messages to the mail server, always signed in as the mailbox (architecture/07, sections 5 and 8.6).</summary>
public interface IMailTransport
{
    /// <summary>Sends the message to all recipients or to none.</summary>
    /// <param name="beforeData">
    /// Runs after the server is ready for the message and before its first byte leaves. If it fails, nothing is sent. Whatever goes
    /// wrong afterwards leaves an unknown outcome.
    /// </param>
    Task<SubmissionResult> SubmitAsync(
        BackEndCredential credential, Submission submission, Func<Task> beforeData, CancellationToken cancellationToken);

    /// <summary>Asks whether the mailbox may send as an address, without sending anything.</summary>
    /// <param name="ownAddress">Of the mailbox. The name to sign in with can be another one.</param>
    Task<ProbeResult> ProbeAsync(BackEndCredential credential, string candidate, string ownAddress, CancellationToken cancellationToken);

    /// <summary>Asks for the size of the largest message the server takes. Nobody signs in for it.</summary>
    /// <returns>Bytes, or 0 if the server names no limit.</returns>
    /// <exception cref="Errors.BackEndUnavailableException">There is no answer.</exception>
    Task<long> GetMaxSizeAsync(string backEndId, CancellationToken cancellationToken);
}
