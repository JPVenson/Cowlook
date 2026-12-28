namespace Cowlook.Core.Rules;

public sealed record MailboxSettingsCapabilities
{
    public static MailboxSettingsCapabilities None { get; } = new();

    public bool AutomaticReply { get; init; }

    /// <summary>Automatic replies can be limited to a period.</summary>
    public bool ReplySchedule { get; init; }

    /// <summary>Senders outside the account's own domains can get another text or none.</summary>
    public bool ExternalReply { get; init; }

    public bool Forwarding { get; init; }

    public int MaxForwardingAddresses { get; init; }
}
