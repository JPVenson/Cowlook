namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Owner">The mailbox, or its domain for an entry of the administrator.</param>
internal sealed record MailcowListedSender(int Id, string Owner, string Pattern, bool IsTrusted);
