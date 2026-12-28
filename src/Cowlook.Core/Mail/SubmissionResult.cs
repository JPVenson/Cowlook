namespace Cowlook.Core.Mail;

/// <param name="Reply">What the server said, cleaned for display.</param>
/// <param name="RefusedRecipients">Addresses the server does not take.</param>
public sealed record SubmissionResult(
    SubmissionOutcome Outcome, string Reply, SubmissionProblem Problem = SubmissionProblem.None, IReadOnlyList<string>? RefusedRecipients = null);
