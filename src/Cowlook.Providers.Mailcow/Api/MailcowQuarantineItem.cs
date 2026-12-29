using Cowlook.Core.Broker;

namespace Cowlook.Providers.Mailcow.Api;

/// <param name="Mailbox">Whom it was for. mailcow has resolved aliases before.</param>
internal sealed record MailcowQuarantineItem(string Mailbox, QuarantinedMessage Message);
