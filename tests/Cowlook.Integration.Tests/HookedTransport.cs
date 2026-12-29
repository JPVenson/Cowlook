using Cowlook.Core.Credentials;
using Cowlook.Core.Mail;

namespace Cowlook.Integration.Tests;

/// <summary>A submission server that is busy for a while.</summary>
internal sealed class HookedTransport(IMailTransport inner) : IMailTransport
{
    public bool IsBusy { get; set; }

    public Task<SubmissionResult> SubmitAsync(BackEndCredential credential, Submission submission, Func<Task> beforeData, CancellationToken cancellationToken) =>
        IsBusy ? Task.FromResult(new SubmissionResult(SubmissionOutcome.Postponed, "421 4.3.0 restarting")) : inner.SubmitAsync(credential, submission, beforeData, cancellationToken);

    public Task<ProbeResult> ProbeAsync(BackEndCredential credential, string candidate, string ownAddress, CancellationToken cancellationToken) =>
        inner.ProbeAsync(credential, candidate, ownAddress, cancellationToken);

    public Task<long> GetMaxSizeAsync(string backEndId, CancellationToken cancellationToken) => inner.GetMaxSizeAsync(backEndId, cancellationToken);
}
