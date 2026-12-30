namespace Cowlook.Providers.Mailcow.Api;

/// <summary>What mailcow keeps with a mailbox about the way of its mail and about messages it holds back.</summary>
/// <param name="QuarantineMail"><c>never</c>, <c>hourly</c>, <c>daily</c> or <c>weekly</c>.</param>
/// <param name="QuarantineKinds"><c>reject</c>, <c>add_header</c> or <c>all</c>.</param>
internal sealed record MailcowTransport(string QuarantineMail, string QuarantineKinds, bool EncryptedArrival, bool EncryptedSending);
