namespace Cowlook.Core.Broker;

/// <param name="Mailbox">The canonical address.</param>
/// <param name="MailboxCreatedAt">When mailcow created the mailbox, as mailcow writes it. Only compared for equality.</param>
/// <param name="Password">The app password if it is new, otherwise null.</param>
public sealed record BrokerSignIn(string Mailbox, string? DisplayName, string MailboxCreatedAt, string GrantId, string? Password)
{
    /// <summary>Never prints the password.</summary>
    public override string ToString() => $"{nameof(BrokerSignIn)} {GrantId}";
}
