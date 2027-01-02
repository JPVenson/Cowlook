namespace Cowlook.Core.Dmarc;

/// <summary>What the owner of the domain asks for, as the reporter found it in the DNS.</summary>
/// <param name="Policy"><c>none</c>, <c>quarantine</c> or <c>reject</c>.</param>
/// <param name="Percent">To how many messages it applies. RFC 9989 has no such number any more.</param>
/// <param name="IsTesting">The policy is announced and not applied yet.</param>
public sealed record DmarcPolicy(string Domain, string Policy, int Percent = 100, bool IsTesting = false);
