namespace Cowlook.Core.Rules;

/// <summary>Sends all mail on that is not marked as spam, before any rule.</summary>
/// <param name="KeepCopy">Without a copy, forwarded mail reaches neither the rules nor the previous script.</param>
public sealed record MailForwarding(bool Enabled, IReadOnlyList<string> Addresses, bool KeepCopy = true)
{
    public static MailForwarding Off { get; } = new(Enabled: false, []);
}
