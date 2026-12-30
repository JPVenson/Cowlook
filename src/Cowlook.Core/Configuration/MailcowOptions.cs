namespace Cowlook.Core.Configuration;

/// <summary>Access to mailcow's sign-in and administration. The two secrets belong to the broker alone (D-102).</summary>
/// <param name="InstanceLabel">Part of the name of every app password cowlook creates.</param>
public sealed record MailcowOptions(string ClientId, SecretFile ClientSecretFile, SecretFile ApiKeyFile, string InstanceLabel)
{
    /// <summary>
    /// People see what mailcow has held back for them, and can have it delivered. mailcow can forbid that to a single mailbox but tells no
    /// other program, so the operator decides for everybody.
    /// </summary>
    public bool ShowsQuarantine { get; init; }

    /// <summary>
    /// People can have mailcow make up addresses that end after some time. As for the quarantine, mailcow can forbid that to a single mailbox
    /// but tells no other program.
    /// </summary>
    public bool OffersTemporaryAddresses { get; init; }

    /// <summary>
    /// People can say how strict mailcow's spam filter is for them, whom it lets through and whom it refuses. Here too mailcow can forbid it to a
    /// single mailbox but tells no other program.
    /// </summary>
    public bool OffersSpamFilter { get; init; }

    /// <summary>The beginning of the name of every app password cowlook creates.</summary>
    public string AppPasswordName => $"cowlook webmail {InstanceLabel}";
}
