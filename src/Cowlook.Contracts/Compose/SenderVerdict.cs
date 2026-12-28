namespace Cowlook.Contracts;

/// <param name="Verdict">One of <c>allowed</c>, <c>denied</c>, <c>unknown</c>. With the last one the mail server decides when the message is sent.</param>
/// <param name="Reason">Why, for example <c>server-refused</c>, <c>enforcement-missing</c>, <c>check-unavailable</c>.</param>
/// <param name="Detail">What the mail server said.</param>
/// <param name="Warning">
/// <c>domain-not-hosted</c> if the mail server does not serve the domain, so that nobody signs the message, <c>plus-address</c> if only the tag behind
/// the plus sign may be the reason for a refusal, or null.
/// </param>
public sealed record SenderVerdict(string Address, string Verdict, string? Reason = null, string? Detail = null, string? Warning = null);
