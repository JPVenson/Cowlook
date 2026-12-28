namespace Cowlook.Core.Mail;

/// <param name="Service">For example <c>imap</c>.</param>
/// <param name="Problem">Null if the service greeted as expected.</param>
public sealed record ServiceProbe(string Service, string Endpoint, string? Problem);
