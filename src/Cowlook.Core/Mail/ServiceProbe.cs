namespace Cowlook.Core.Mail;

/// <param name="Service">For example <c>imap</c>.</param>
/// <param name="Problem">For the operator. Null if the service answered as expected.</param>
public sealed record ServiceProbe(string Service, string Endpoint, string? Problem = null, ProbeFailure Failure = ProbeFailure.None);
