namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Mailbox">Null for an administrator and for a mailbox that is not active.</param>
internal sealed record MailcowProfile(string? Mailbox, string? DisplayName);
