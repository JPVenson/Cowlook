namespace Cowlook.Core.Broker;

/// <param name="Domains">The mailbox's own domain and its alias domains.</param>
/// <param name="Senders">What the mailbox may send as, as far as mailcow lists it.</param>
public sealed record MailboxDetails(string? DisplayName, IReadOnlyList<string> Domains, IReadOnlyList<ListedSender> Senders);
