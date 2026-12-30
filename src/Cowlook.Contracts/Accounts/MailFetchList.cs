namespace Cowlook.Contracts;

/// <param name="Sources">Where mail can be fetched from. Empty if the administrator has set nothing up for this mailbox.</param>
public sealed record MailFetchList(IReadOnlyList<MailSource> Sources, IReadOnlyList<MailFetch> Items);
